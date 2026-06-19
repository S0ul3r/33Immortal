namespace Immortal33.Core.Memory;

/// <summary>
/// Installs log-only hooks after the currency movups (movaps reload site).
/// The store always runs in original game code; the cave only logs and reloads xmm6.
/// </summary>
public sealed class PickupTraceHooks : IDisposable
{
    private readonly HookManager _hooks;
    private readonly PickupTraceBuffer _buffer;
    private readonly List<(IntPtr HookAddress, int SiteIndex)> _sites = new();

    public PickupTraceBuffer Buffer => _buffer;
    public IReadOnlyList<(IntPtr HookAddress, int SiteIndex)> Sites => _sites;

    public PickupTraceHooks(GameProcess process, PatternEntry pattern)
    {
        _hooks = new HookManager(process);
        _buffer = new PickupTraceBuffer(process);
        ResolveSites(process, pattern);
    }

    private void ResolveSites(GameProcess process, PatternEntry pattern)
    {
        int siteIndex = 0;
        foreach (string aob in pattern.AllSignatures())
        {
            PatternScanner.ScanResult result = PatternScanner.Scan(process, aob);
            if (!result.Found || !result.IsUnique)
                continue;

            IntPtr hookAddress = result.Address + CurrencyPickupHookLayout.TraceHookOffset;
            if (_sites.Exists(s => s.HookAddress == hookAddress))
                continue;

            if (!process.CanPatch(hookAddress, CurrencyPickupHookLayout.TraceHookLength))
                continue;

            _sites.Add((hookAddress, siteIndex++));
        }
    }

    public void InstallAll()
    {
        long buf = _buffer.Address.ToInt64();
        foreach ((IntPtr address, int siteIndex) in _sites)
        {
            _hooks.Install(address, CurrencyPickupHookLayout.TraceHookLength, (cave, ret) =>
                BuildLogTrampoline(cave, ret, siteIndex, buf));
        }
    }

    public void RemoveAll() => _hooks.RemoveAll();

    internal static byte[] BuildLogTrampoline(IntPtr cave, IntPtr returnTarget, int siteIndex, long bufferAddress)
    {
        var code = new List<byte>();

        code.AddRange(new byte[] { 0x51, 0x52, 0x50, 0x41, 0x52 });
        code.AddRange(X64.MovRegImm64(10, bufferAddress));

        // Re-entrancy guard: skip logging if already inside a hook (still reload xmm6 below).
        code.AddRange(new byte[] { 0x31, 0xC0 });
        code.AddRange(new byte[] { 0xBA, 0x01, 0x00, 0x00, 0x00 });
        code.AddRange(new byte[] { 0xF0, 0x41, 0x0F, 0xB1, 0x92 });
        code.AddRange(BitConverter.GetBytes(PickupTraceBuffer.InHookOffset));
        int jnzSkipLog = code.Count;
        code.AddRange(new byte[] { 0x0F, 0x85, 0x00, 0x00, 0x00, 0x00 });

        code.AddRange(new byte[] { 0xF0, 0x41, 0xFF, 0x02 });
        code.AddRange(new byte[] { 0x41, 0x8B, 0x02 });
        code.AddRange(new byte[] { 0xFF, 0xC8 });
        code.AddRange(new byte[] { 0x3D });
        code.AddRange(BitConverter.GetBytes(PickupTraceBuffer.MaxEntries));
        int jgeSkip = code.Count;
        code.AddRange(new byte[] { 0x7D, 0x00 });

        code.AddRange(new byte[] { 0x6B, 0xC0, PickupTraceBuffer.EntrySize });
        code.AddRange(new byte[] { 0x49, 0x8D, 0x90 });
        code.AddRange(BitConverter.GetBytes(PickupTraceBuffer.EntriesOffset));
        code.AddRange(new byte[] { 0x48, 0x01, 0xD0 });

        code.AddRange(new byte[] { 0xC7, 0x00 });
        code.AddRange(BitConverter.GetBytes(siteIndex));
        code.AddRange(new byte[] { 0x48, 0x89, 0x48, 0x04 });
        code.AddRange(new byte[] { 0xF3, 0x0F, 0x2C, 0xCE });
        code.AddRange(new byte[] { 0x89, 0x48, 0x0C });
        code.AddRange(new byte[] { 0x66, 0x0F, 0x7E, 0xF1 });
        code.AddRange(new byte[] { 0x89, 0x50, 0x10 });

        int skipLog = code.Count;
        code[jgeSkip + 1] = (byte)(skipLog - (jgeSkip + 2));

        code.AddRange(new byte[] { 0x41, 0xC7, 0x82 });
        code.AddRange(BitConverter.GetBytes(PickupTraceBuffer.InHookOffset));
        code.AddRange(new byte[] { 0x00, 0x00, 0x00, 0x00 });

        PatchRel32(code, jnzSkipLog + 2, skipLog);

        code.AddRange(new byte[] { 0x41, 0x5A, 0x58, 0x5A, 0x59 });

        code.AddRange(CurrencyPickupHookLayout.MovupsReload);
        IntPtr jmpFrom = cave + code.Count;
        code.AddRange(X64.JmpRel32(jmpFrom, returnTarget));

        return code.ToArray();
    }

    private static void PatchRel32(List<byte> code, int relOffset, int target)
    {
        int rel = target - (relOffset + 4);
        byte[] bytes = BitConverter.GetBytes(rel);
        code[relOffset] = bytes[0];
        code[relOffset + 1] = bytes[1];
        code[relOffset + 2] = bytes[2];
        code[relOffset + 3] = bytes[3];
    }

    public void Dispose()
    {
        RemoveAll();
        _buffer.Free();
    }
}

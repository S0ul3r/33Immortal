namespace Immortal33.Core.Memory;

/// <summary>
/// One installed code-cave hook. Disabling restores the original bytes and frees the cave,
/// so the game is left exactly as it was found.
/// </summary>
public sealed class InjectedHook
{
    private readonly GameProcess _process;
    private readonly IntPtr _injectAddress;
    private readonly byte[] _originalBytes;
    private IntPtr _cave;
    private bool _installed;

    internal InjectedHook(GameProcess process, IntPtr injectAddress, byte[] originalBytes, IntPtr cave)
    {
        _process = process;
        _injectAddress = injectAddress;
        _originalBytes = originalBytes;
        _cave = cave;
        _installed = true;
    }

    public IntPtr CaveAddress => _cave;
    public bool Installed => _installed;

    public void Remove()
    {
        if (!_installed)
            return;

        try
        {
            _process.WriteBytes(_injectAddress, _originalBytes);
        }
        catch (MemoryAccessException)
        {
            // Game may have already exited; still free the cave below.
        }

        _process.Free(_cave);
        _cave = IntPtr.Zero;
        _installed = false;
    }
}

/// <summary>
/// Installs detour hooks: allocates a code cave near the injection site, writes a trampoline,
/// and redirects the original instruction(s) into it with a rel32 jump.
/// </summary>
public sealed class HookManager
{
    private readonly GameProcess _process;
    private readonly List<InjectedHook> _hooks = new();

    public HookManager(GameProcess process) => _process = process;

    /// <summary>
    /// Installs a code-cave hook at <paramref name="injectAddress"/>.
    /// <paramref name="buildTrampoline"/> receives the allocated cave address and the return
    /// address (injectAddress + overwriteBytes) and must return the full cave body, including
    /// the stolen original bytes and a final jump back to the return address.
    /// </summary>
    public InjectedHook Install(
        IntPtr injectAddress,
        int overwriteBytes,
        Func<IntPtr, IntPtr, byte[]> buildTrampoline,
        int caveSize = 256)
    {
        if (overwriteBytes < 5)
            throw new ArgumentOutOfRangeException(nameof(overwriteBytes), "Need at least 5 bytes to place a rel32 jump.");

        byte[] original = _process.ReadBytes(injectAddress, overwriteBytes);

        IntPtr cave = _process.Allocate(caveSize, injectAddress);
        try
        {
            IntPtr returnAddress = injectAddress + overwriteBytes;

            byte[] trampoline = buildTrampoline(cave, returnAddress);
            if (trampoline.Length > caveSize)
                throw new InvalidOperationException($"Trampoline ({trampoline.Length} bytes) exceeds cave size ({caveSize}).");

            _process.WriteBytes(cave, trampoline);

            byte[] detour = X64.JmpRel32Padded(injectAddress, cave, overwriteBytes);
            _process.WriteBytes(injectAddress, detour);

            var hook = new InjectedHook(_process, injectAddress, original, cave);
            _hooks.Add(hook);
            return hook;
        }
        catch
        {
            _process.Free(cave);
            throw;
        }
    }

    /// <summary>Removes every hook installed through this manager.</summary>
    public void RemoveAll()
    {
        for (int i = _hooks.Count - 1; i >= 0; i--)
            _hooks[i].Remove();
        _hooks.Clear();
    }
}

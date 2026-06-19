using System.Runtime.InteropServices;
using static Immortal33.Core.Memory.DebugNative;
using static Immortal33.Core.Memory.NativeMethods;

namespace Immortal33.Core.Memory;

/// <summary>
/// Watches the bone counter in memory. When bones increase, briefly samples thread
/// registers (read-only) to capture rcx at pickup sites — no code patches or debugger.
/// </summary>
public sealed class PickupPollTrace
{
    private readonly GameProcess _process;
    private readonly IntPtr _boneCounterAddress;
    private readonly Dictionary<ulong, int> _siteByRip;
    private readonly List<PickupTraceEntry> _entries = new();
    private readonly object _entryLock = new();

    public IReadOnlyList<PickupTraceEntry> Entries
    {
        get { lock (_entryLock) return _entries.ToList(); }
    }

    public PickupPollTrace(GameProcess process, IEnumerable<(IntPtr Address, int SiteIndex)> sites, IntPtr boneCounterAddress)
    {
        _process = process;
        _boneCounterAddress = boneCounterAddress;
        _siteByRip = sites.ToDictionary(s => (ulong)s.Address.ToInt64(), s => s.SiteIndex);
    }

    public static List<(IntPtr Address, int SiteIndex)> ResolveSites(GameProcess process, PatternEntry pattern)
    {
        var sites = new List<(IntPtr, int)>();
        int siteIndex = 0;
        foreach (string aob in pattern.AllSignatures())
        {
            PatternScanner.ScanResult result = PatternScanner.Scan(process, aob);
            if (!result.Found || !result.IsUnique)
                continue;

            if (sites.Exists(s => s.Item1 == result.Address))
                continue;

            sites.Add((result.Address, siteIndex++));
        }

        return sites;
    }

    public async Task RunAsync(TimeSpan duration, CancellationToken cancel = default)
    {
        int lastBones = _process.ReadInt32(_boneCounterAddress);
        Console.WriteLine($"Watching bones at 0x{_boneCounterAddress.ToInt64():X} (current={lastBones})");
        Console.WriteLine("Pick up BONE STACKS from the ground (not XP orbs) during the trace window.");
        Console.WriteLine();

        var deadline = DateTime.UtcNow + duration;

        while (DateTime.UtcNow < deadline && !cancel.IsCancellationRequested)
        {
            await Task.Delay(50, cancel);

            int bones;
            try
            {
                bones = _process.ReadInt32(_boneCounterAddress);
            }
            catch (MemoryAccessException)
            {
                continue;
            }

            if (bones <= lastBones)
                continue;

            int gained = bones - lastBones;
            lastBones = bones;
            Console.WriteLine($"  Bones +{gained} (total {bones}) — sampling CPU...");

            for (int burst = 0; burst < 30; burst++)
            {
                SampleThreads(gained);
                await Task.Delay(5, cancel);
            }
        }
    }

    private void SampleThreads(int expectedGain)
    {
        IntPtr snap = CreateToolhelp32Snapshot(Th32csSnapthread, 0);
        if (snap == IntPtr.Zero || snap == new IntPtr(-1))
            return;

        try
        {
            var entry = new ThreadEntry32 { dwSize = (uint)Marshal.SizeOf<ThreadEntry32>() };
            if (!Thread32First(snap, ref entry))
                return;

            do
            {
                if (entry.th32OwnerProcessId != (uint)_process.ProcessId)
                    continue;

                TrySampleThread((int)entry.th32ThreadId, expectedGain);
            } while (Thread32Next(snap, ref entry));
        }
        finally
        {
            CloseHandle(snap);
        }
    }

    private void TrySampleThread(int threadId, int expectedGain)
    {
        IntPtr hThread = OpenThread(
            ThreadAccess.GetContext | ThreadAccess.SuspendResume,
            false,
            threadId);
        if (hThread == IntPtr.Zero)
            return;

        try
        {
            if (SuspendThread(hThread) == uint.MaxValue)
                return;

            try
            {
                if (!ThreadContextReader.TryRead(hThread, out ThreadContextReader.ThreadCpuSnapshot cpu))
                    return;

                if (!_siteByRip.TryGetValue(cpu.Rip, out int siteIndex))
                    return;

                int amount = (int)BitConverter.ToSingle(BitConverter.GetBytes(cpu.Xmm6Bits), 0);
                if (amount is < 1 or > 15)
                    return;

                lock (_entryLock)
                {
                    _entries.Add(new PickupTraceEntry(siteIndex, (long)cpu.Rcx, amount, cpu.Xmm6Bits));
                }
            }
            finally
            {
                ResumeThread(hThread);
            }
        }
        finally
        {
            CloseHandle(hThread);
        }
    }
}

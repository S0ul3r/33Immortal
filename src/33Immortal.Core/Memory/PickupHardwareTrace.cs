using System.Runtime.InteropServices;
using static Immortal33.Core.Memory.DebugNative;
using static Immortal33.Core.Memory.NativeMethods;

namespace Immortal33.Core.Memory;

/// <summary>
/// Logs currency pickup sites via CPU hardware breakpoints — no game code is patched.
/// </summary>
public sealed class PickupHardwareTrace : IDisposable
{
    private const int ContextSize = 0x4D0;

    // AMD64 CONTEXT field offsets (Windows SDK).
    private const int ContextFlagsOffset = 0x30;
    private const int Dr0Offset = 0x48;
    private const int Dr6Offset = 0x68;
    private const int Dr7Offset = 0x70;
    private const int RipOffset = 0xF8;

    private readonly int _processId;
    private readonly IntPtr _processHandle;
    private readonly List<(IntPtr Address, int SiteIndex)> _sites;
    private readonly List<PickupTraceEntry> _entries = new();
    private readonly object _entryLock = new();
    private bool _debugging;

    public IReadOnlyList<(IntPtr Address, int SiteIndex)> Sites => _sites;
    public IReadOnlyList<PickupTraceEntry> Entries
    {
        get { lock (_entryLock) return _entries.ToList(); }
    }

    public PickupHardwareTrace(int processId, IEnumerable<(IntPtr Address, int SiteIndex)> sites)
    {
        _processId = processId;
        _sites = sites.ToList();
        _processHandle = OpenProcess(ProcessAccess.AllAccess, false, processId);
        if (_processHandle == IntPtr.Zero)
            throw new MemoryAccessException($"OpenProcess failed (error {Marshal.GetLastWin32Error()}). Run as Administrator.");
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

    public void Run(TimeSpan duration, CancellationToken cancel = default)
    {
        if (_sites.Count == 0)
            throw new InvalidOperationException("No pickup sites to trace.");
        if (_sites.Count > 4)
            throw new InvalidOperationException("Hardware trace supports at most 4 sites.");

        if (!DebugActiveProcess(_processId))
            throw new MemoryAccessException($"DebugActiveProcess failed (error {Marshal.GetLastWin32Error()}). Close other debuggers and run as Administrator.");

        _debugging = true;
        DebugSetProcessKillOnExit(false);

        var deadline = DateTime.UtcNow + duration;
        bool exitProcess = false;

        try
        {
            while (!exitProcess && DateTime.UtcNow < deadline && !cancel.IsCancellationRequested)
            {
                if (!WaitForDebugEvent(out DebugEvent evt, 250))
                    continue;

                switch (evt.dwDebugEventCode)
                {
                    case CreateProcessDebugEvent:
                        ApplyBreakpoints(evt.u.CreateProcessThreadHandle);
                        ApplyBreakpointsToAllThreads();
                        ContinueDebugEvent(evt.dwProcessId, evt.dwThreadId, DbgContinue);
                        break;

                    case CreateThreadDebugEvent:
                        ApplyBreakpoints(evt.u.CreateThreadHandle);
                        ContinueDebugEvent(evt.dwProcessId, evt.dwThreadId, DbgContinue);
                        break;

                    case ExceptionDebugEvent:
                        TryLogHardwareBreakpoint(evt);
                        ContinueDebugEvent(evt.dwProcessId, evt.dwThreadId, DbgContinue);
                        break;

                    case ExitProcessDebugEvent:
                        exitProcess = true;
                        ContinueDebugEvent(evt.dwProcessId, evt.dwThreadId, DbgContinue);
                        break;

                    default:
                        ContinueDebugEvent(evt.dwProcessId, evt.dwThreadId, DbgContinue);
                        break;
                }
            }
        }
        finally
        {
            DetachDebugger();
        }
    }

    private void TryLogHardwareBreakpoint(DebugEvent evt)
    {
        uint code = evt.u.ExceptionCode;
        if (code is not (ExceptionBreakpoint or ExceptionSingleStep))
            return;

        IntPtr hThread = OpenThread(
            ThreadAccess.GetContext | ThreadAccess.SetContext | ThreadAccess.SuspendResume,
            false,
            evt.dwThreadId);
        if (hThread == IntPtr.Zero)
            return;

        try
        {
            if (!ReadContextBuffer(hThread, out byte[] ctx))
                return;

            BitConverter.GetBytes(ContextTrace).CopyTo(ctx, ContextFlagsOffset);
            if (!GetThreadContextBuffer(hThread, ctx))
                return;

            ulong rip = BitConverter.ToUInt64(ctx, RipOffset);
            ulong match = (ulong)evt.u.ExceptionAddress.ToInt64();
            int siteIndex = FindSiteIndex(rip);
            if (siteIndex < 0)
                siteIndex = FindSiteIndex(match);
            if (siteIndex < 0)
                return;

            ulong rcx = BitConverter.ToUInt64(ctx, 0x80);
            uint xmm6Bits = BitConverter.ToUInt32(ctx, 0x200);
            int amount = (int)BitConverter.ToSingle(BitConverter.GetBytes(xmm6Bits), 0);

            lock (_entryLock)
                _entries.Add(new PickupTraceEntry(siteIndex, (long)rcx, amount, xmm6Bits));

            BitConverter.GetBytes(0UL).CopyTo(ctx, Dr6Offset);
            BitConverter.GetBytes(ContextDebugRegisters).CopyTo(ctx, ContextFlagsOffset);
            SetThreadContextBuffer(hThread, ctx);
        }
        finally
        {
            CloseHandle(hThread);
        }
    }

    private int FindSiteIndex(ulong rip)
    {
        for (int i = 0; i < _sites.Count; i++)
        {
            if ((ulong)_sites[i].Address.ToInt64() == rip)
                return _sites[i].SiteIndex;
        }

        return -1;
    }

    private void ApplyBreakpointsToAllThreads()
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
                if ((int)entry.th32OwnerProcessId != _processId)
                    continue;

                IntPtr hThread = OpenThread(
                    ThreadAccess.GetContext | ThreadAccess.SetContext | ThreadAccess.SuspendResume,
                    false,
                    (int)entry.th32ThreadId);
                if (hThread == IntPtr.Zero)
                    continue;

                try
                {
                    ApplyBreakpoints(hThread);
                }
                finally
                {
                    CloseHandle(hThread);
                }
            } while (Thread32Next(snap, ref entry));
        }
        finally
        {
            CloseHandle(snap);
        }
    }

    private void ApplyBreakpoints(IntPtr hThread)
    {
        if (!ReadContextBuffer(hThread, out byte[] ctx))
            return;

        BitConverter.GetBytes(ContextDebugRegisters).CopyTo(ctx, ContextFlagsOffset);

        if (_sites.Count > 0)
            BitConverter.GetBytes((ulong)_sites[0].Address.ToInt64()).CopyTo(ctx, Dr0Offset);
        if (_sites.Count > 1)
            BitConverter.GetBytes((ulong)_sites[1].Address.ToInt64()).CopyTo(ctx, Dr0Offset + 8);
        if (_sites.Count > 2)
            BitConverter.GetBytes((ulong)_sites[2].Address.ToInt64()).CopyTo(ctx, Dr0Offset + 16);
        if (_sites.Count > 3)
            BitConverter.GetBytes((ulong)_sites[3].Address.ToInt64()).CopyTo(ctx, Dr0Offset + 24);

        ulong dr7 = 0;
        if (_sites.Count > 0) dr7 |= 1UL << 0;
        if (_sites.Count > 1) dr7 |= 1UL << 2;
        if (_sites.Count > 2) dr7 |= 1UL << 4;
        if (_sites.Count > 3) dr7 |= 1UL << 6;
        BitConverter.GetBytes(dr7).CopyTo(ctx, Dr7Offset);
        BitConverter.GetBytes(0UL).CopyTo(ctx, Dr6Offset);

        SetThreadContextBuffer(hThread, ctx);
    }

    private static bool ReadContextBuffer(IntPtr hThread, out byte[] ctx)
    {
        ctx = new byte[ContextSize];
        BitConverter.GetBytes(ContextDebugRegisters).CopyTo(ctx, ContextFlagsOffset);
        return GetThreadContextBuffer(hThread, ctx);
    }

    private static bool GetThreadContextBuffer(IntPtr hThread, byte[] ctx)
    {
        int size = ctx.Length;
        IntPtr ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.Copy(ctx, 0, ptr, size);
            bool ok = GetThreadContext(hThread, ptr);
            if (ok)
                Marshal.Copy(ptr, ctx, 0, size);
            return ok;
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    private static bool SetThreadContextBuffer(IntPtr hThread, byte[] ctx)
    {
        int size = ctx.Length;
        IntPtr ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.Copy(ctx, 0, ptr, size);
            return SetThreadContext(hThread, ptr);
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetThreadContext(IntPtr hThread, IntPtr lpContext);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetThreadContext(IntPtr hThread, IntPtr lpContext);

    private void DetachDebugger()
    {
        if (!_debugging)
            return;

        _debugging = false;
        ClearBreakpointsOnAllThreads();
        DebugActiveProcessStop(_processHandle);
    }

    private void ClearBreakpointsOnAllThreads()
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
                if ((int)entry.th32OwnerProcessId != _processId)
                    continue;

                IntPtr hThread = OpenThread(
                    ThreadAccess.GetContext | ThreadAccess.SetContext | ThreadAccess.SuspendResume,
                    false,
                    (int)entry.th32ThreadId);
                if (hThread == IntPtr.Zero)
                    continue;

                try
                {
                    if (!ReadContextBuffer(hThread, out byte[] ctx))
                        continue;

                    BitConverter.GetBytes(0UL).CopyTo(ctx, Dr0Offset);
                    BitConverter.GetBytes(0UL).CopyTo(ctx, Dr0Offset + 8);
                    BitConverter.GetBytes(0UL).CopyTo(ctx, Dr0Offset + 16);
                    BitConverter.GetBytes(0UL).CopyTo(ctx, Dr0Offset + 24);
                    BitConverter.GetBytes(0UL).CopyTo(ctx, Dr6Offset);
                    BitConverter.GetBytes(0UL).CopyTo(ctx, Dr7Offset);
                    SetThreadContextBuffer(hThread, ctx);
                }
                finally
                {
                    CloseHandle(hThread);
                }
            } while (Thread32Next(snap, ref entry));
        }
        finally
        {
            CloseHandle(snap);
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DebugSetProcessKillOnExit(bool killOnExit);

    public void Dispose()
    {
        DetachDebugger();
        if (_processHandle != IntPtr.Zero)
            CloseHandle(_processHandle);
    }
}

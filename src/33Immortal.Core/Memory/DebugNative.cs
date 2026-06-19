using System.Runtime.InteropServices;

namespace Immortal33.Core.Memory;

internal static class DebugNative
{
    public const uint DbgContinue = 0x00010002;

    public const uint ExceptionBreakpoint = 0x80000003;
    public const uint ExceptionSingleStep = 0x80000004;

    public const uint ContextAmd64 = 0x00100000;
    public const uint ContextControl = ContextAmd64 | 0x00000001;
    public const uint ContextInteger = ContextAmd64 | 0x00000002;
    public const uint ContextFloatingPoint = ContextAmd64 | 0x00000008;
    public const uint ContextDebugRegisters = ContextAmd64 | 0x00000010;
    public const uint ContextXmmRegisters = ContextAmd64 | 0x00000040;

    public const uint ContextTrace =
        ContextControl | ContextInteger | ContextFloatingPoint | ContextDebugRegisters | ContextXmmRegisters;

    [Flags]
    public enum ThreadAccess : uint
    {
        GetContext = 0x0008,
        SetContext = 0x0010,
        SuspendResume = 0x0002,
        QueryInformation = 0x0040,
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DebugActiveProcess(int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DebugActiveProcessStop(IntPtr hProcess);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool WaitForDebugEvent(out DebugEvent lpDebugEvent, uint dwMilliseconds);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool ContinueDebugEvent(int dwProcessId, int dwThreadId, uint dwContinueStatus);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern IntPtr OpenThread(ThreadAccess dwDesiredAccess, bool bInheritHandle, int dwThreadId);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern IntPtr CreateToolhelp32Snapshot(uint dwFlags, int th32ProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool Thread32First(IntPtr hSnapshot, ref ThreadEntry32 lpte);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool Thread32Next(IntPtr hSnapshot, ref ThreadEntry32 lpte);

    public const uint Th32csSnapthread = 0x00000004;

    [StructLayout(LayoutKind.Sequential)]
    public struct ThreadEntry32
    {
        public uint dwSize;
        public uint cntUsage;
        public uint th32ThreadId;
        public uint th32OwnerProcessId;
        public int tpBasePri;
        public int tpDeltaPri;
        public uint dwFlags;
    }

    /// <summary>Win64 DEBUG_EVENT — union payload uses blittable explicit offsets only.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct DebugEvent
    {
        public uint dwDebugEventCode;
        public int dwProcessId;
        public int dwThreadId;
        public DebugEventUnion u;
    }

    [StructLayout(LayoutKind.Explicit, Size = 160)]
    public struct DebugEventUnion
    {
        [FieldOffset(0)] public uint ExceptionCode;
        [FieldOffset(16)] public IntPtr ExceptionAddress;

        [FieldOffset(0)] public IntPtr CreateThreadHandle;
        [FieldOffset(16)] public IntPtr CreateProcessThreadHandle;
    }

    public const uint ExceptionDebugEvent = 1;
    public const uint CreateThreadDebugEvent = 2;
    public const uint CreateProcessDebugEvent = 3;
    public const uint ExitProcessDebugEvent = 5;
}

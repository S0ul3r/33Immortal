using System.Runtime.InteropServices;
using static Immortal33.Core.Memory.DebugNative;
using static Immortal33.Core.Memory.NativeMethods;

namespace Immortal33.Core.Memory;

/// <summary>Reads x64 thread registers without modifying them.</summary>
internal static class ThreadContextReader
{
    private const int ContextSize = 0x4D0;
    private const int ContextFlagsOffset = 0x30;
    private const int RaxOffset = 0x78;
    private const int RcxOffset = 0x80;
    private const int RipOffset = 0xF8;
    private const int Xmm6Offset = 0x200;

    public readonly record struct ThreadCpuSnapshot(ulong Rip, ulong Rax, ulong Rcx, uint Xmm6Bits);

    public static bool TryRead(IntPtr hThread, out ThreadCpuSnapshot snapshot)
    {
        snapshot = default;
        var ctx = new byte[ContextSize];
        BitConverter.GetBytes(ContextTrace).CopyTo(ctx, ContextFlagsOffset);

        if (!GetThreadContext(hThread, ctx))
            return false;

        snapshot = new ThreadCpuSnapshot(
            BitConverter.ToUInt64(ctx, RipOffset),
            BitConverter.ToUInt64(ctx, RaxOffset),
            BitConverter.ToUInt64(ctx, RcxOffset),
            BitConverter.ToUInt32(ctx, Xmm6Offset));
        return true;
    }

    private static bool GetThreadContext(IntPtr hThread, byte[] ctx)
    {
        IntPtr ptr = Marshal.AllocHGlobal(ctx.Length);
        try
        {
            Marshal.Copy(ctx, 0, ptr, ctx.Length);
            bool ok = NativeGetThreadContext(hThread, ptr);
            if (ok)
                Marshal.Copy(ptr, ctx, 0, ctx.Length);
            return ok;
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    [DllImport("kernel32.dll", SetLastError = true, EntryPoint = "GetThreadContext")]
    private static extern bool NativeGetThreadContext(IntPtr hThread, IntPtr lpContext);
}

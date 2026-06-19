using System.Runtime.InteropServices;
using static Immortal33.Core.Memory.NativeMethods;

namespace Immortal33.Core.Memory;

/// <summary>Scans committed readable process memory for byte patterns or pointer values.</summary>
public static class ProcessMemoryScanner
{
    private const uint PageReadonly = 0x02;
    private const uint PageExecuteRead = 0x20;
    private const uint PageWritable = 0x04;
    private const uint PageExecuteReadwrite = 0x40;
    private const uint PageWritcopy = 0x08;
    private const uint PageExecuteWritcopy = 0x80;

    public static List<IntPtr> ScanBytes(GameProcess process, ReadOnlySpan<byte> pattern)
    {
        var hits = new List<IntPtr>();
        if (pattern.IsEmpty)
            return hits;

        byte[] needle = pattern.ToArray();
        EnumerateReadableRegions(process, (baseAddr, size) => ScanRegion(process, baseAddr, size, needle, hits));
        return hits;
    }

    public static List<IntPtr> ScanQword(GameProcess process, ulong value)
    {
        Span<byte> pattern = stackalloc byte[8];
        BitConverter.TryWriteBytes(pattern, value);
        return ScanBytes(process, pattern);
    }

    private static void EnumerateReadableRegions(GameProcess process, Action<long, long> visit)
    {
        GetSystemInfo(out SystemInfo sys);
        long min = sys.lpMinimumApplicationAddress.ToInt64();
        long max = sys.lpMaximumApplicationAddress.ToInt64();
        IntPtr handle = process.NativeHandle;

        for (long addr = min; addr < max;)
        {
            if (VirtualQueryEx(handle, (IntPtr)addr, out MemoryBasicInformation mbi, Marshal.SizeOf<MemoryBasicInformation>()) == 0)
                break;

            long regionBase = mbi.BaseAddress.ToInt64();
            long regionSize = mbi.RegionSize.ToInt64();
            if (regionSize <= 0)
            {
                addr += 0x1000;
                continue;
            }

            if (mbi.State == MemCommit && IsReadable(mbi.Protect))
                visit(regionBase, regionSize);

            addr = regionBase + regionSize;
        }
    }

    private static bool IsReadable(uint protect)
    {
        if ((protect & PageGuard) != 0)
            return false;

        uint readable = PageReadonly | PageReadwrite | PageExecuteRead | PageExecuteReadwrite | PageWritable | PageWritcopy | PageExecuteWritcopy;
        return (protect & readable) != 0;
    }

    private static void ScanRegion(GameProcess process, long baseAddr, long size, byte[] pattern, List<IntPtr> hits)
    {
        const int chunk = 1 << 20;
        for (long offset = 0; offset < size; offset += chunk)
        {
            int readSize = (int)Math.Min(chunk + pattern.Length, size - offset);
            if (readSize < pattern.Length)
                continue;

            byte[] data;
            try
            {
                data = process.ReadBytes((IntPtr)(baseAddr + offset), readSize);
            }
            catch (MemoryAccessException)
            {
                continue;
            }

            int limit = data.Length - pattern.Length;
            for (int i = 0; i <= limit; i++)
            {
                if (data.AsSpan(i, pattern.Length).SequenceEqual(pattern))
                    hits.Add((IntPtr)(baseAddr + offset + i));
            }
        }
    }
}

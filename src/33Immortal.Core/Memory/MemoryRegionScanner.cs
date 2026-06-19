using System.Runtime.InteropServices;
using static Immortal33.Core.Memory.NativeMethods;

namespace Immortal33.Core.Memory;

/// <summary>Scans committed private writable memory for a 32-bit value.</summary>
public static class MemoryRegionScanner
{
    public static List<IntPtr> ScanInt32(GameProcess process, int value)
    {
        var hits = new List<IntPtr>();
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

            if (mbi.State == MemCommit
                && mbi.Type == MemPrivate
                && (mbi.Protect & PageGuard) == 0
                && (mbi.Protect == PageReadwrite || mbi.Protect == PageExecuteReadwrite))
            {
                ScanRegion(process, regionBase, regionSize, value, hits);
            }

            addr = regionBase + regionSize;
        }

        return hits;
    }

    private static void ScanRegion(GameProcess process, long baseAddr, long size, int value, List<IntPtr> hits)
    {
        const int chunk = 1 << 20;
        byte[] needle = BitConverter.GetBytes(value);

        for (long offset = 0; offset < size; offset += chunk)
        {
            int readSize = (int)Math.Min(chunk, size - offset);
            byte[] data;
            try
            {
                data = process.ReadBytes((IntPtr)(baseAddr + offset), readSize);
            }
            catch (MemoryAccessException)
            {
                continue;
            }

            for (int i = 0; i <= data.Length - 4; i++)
            {
                if (data[i] == needle[0]
                    && data[i + 1] == needle[1]
                    && data[i + 2] == needle[2]
                    && data[i + 3] == needle[3])
                {
                    hits.Add((IntPtr)(baseAddr + offset + i));
                }
            }
        }
    }
}

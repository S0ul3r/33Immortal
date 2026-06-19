using System.Diagnostics;
using System.Runtime.InteropServices;
using static Immortal33.Core.Memory.NativeMethods;

namespace Immortal33.Core.Memory;

/// <summary>
/// Represents an attached game process: owns the process handle and exposes
/// read / write / allocate primitives plus the GameAssembly.dll module bounds.
/// </summary>
public sealed class GameProcess : IDisposable
{
    public const string DefaultProcessName = "33Immortals";
    public const string ModuleName = "GameAssembly.dll";

    private IntPtr _handle;
    private bool _disposed;

    public int ProcessId { get; }
    public IntPtr ModuleBase { get; }
    public int ModuleSize { get; }

    private GameProcess(int processId, IntPtr handle, IntPtr moduleBase, int moduleSize)
    {
        ProcessId = processId;
        _handle = handle;
        ModuleBase = moduleBase;
        ModuleSize = moduleSize;
    }

    /// <summary>Finds the running game by process name, or returns null if not found.</summary>
    public static GameProcess? Attach(string processName = DefaultProcessName)
    {
        Process? proc = Process.GetProcessesByName(processName).FirstOrDefault();
        return proc is null ? null : Attach(proc.Id);
    }

    /// <summary>Attaches to a specific process id. Returns null if the process or module is unavailable.</summary>
    public static GameProcess? Attach(int processId)
    {
        Process proc;
        try
        {
            proc = Process.GetProcessById(processId);
        }
        catch (ArgumentException)
        {
            return null;
        }

        ProcessModule? module = FindModule(proc, ModuleName);
        if (module is null)
            return null;

        IntPtr handle = OpenProcess(
            ProcessAccess.VmOperation | ProcessAccess.VmRead | ProcessAccess.VmWrite | ProcessAccess.QueryInformation,
            false, processId);

        if (handle == IntPtr.Zero)
            throw new MemoryAccessException($"OpenProcess failed (error {Marshal.GetLastWin32Error()}). Run the trainer as Administrator.");

        return new GameProcess(processId, handle, module.BaseAddress, module.ModuleMemorySize);
    }

    private static ProcessModule? FindModule(Process proc, string name)
    {
        try
        {
            foreach (ProcessModule m in proc.Modules)
            {
                if (string.Equals(m.ModuleName, name, StringComparison.OrdinalIgnoreCase))
                    return m;
            }
        }
        catch
        {
            // Modules can be momentarily inaccessible while the game starts up.
        }
        return null;
    }

    public bool IsAlive
    {
        get
        {
            try
            {
                return !Process.GetProcessById(ProcessId).HasExited;
            }
            catch
            {
                return false;
            }
        }
    }

    public byte[] ReadBytes(IntPtr address, int count)
    {
        var buffer = new byte[count];
        if (!ReadProcessMemory(_handle, address, buffer, count, out IntPtr read) || read.ToInt64() != count)
            throw new MemoryAccessException($"ReadProcessMemory failed at 0x{address.ToInt64():X} (error {Marshal.GetLastWin32Error()}).");
        return buffer;
    }

    /// <summary>Checks whether a patch of <paramref name="length"/> bytes can be written at <paramref name="address"/>.</summary>
    public bool CanPatch(IntPtr address, int length)
    {
        if (!TryGetProtectRegion(address, length, out IntPtr pageBase, out int regionSize))
            return false;

        if (!VirtualProtectEx(_handle, pageBase, (IntPtr)regionSize, MemoryProtection.ExecuteReadWrite, out MemoryProtection old))
            return false;

        try
        {
            byte[] probe = new byte[1];
            if (!ReadProcessMemory(_handle, address, probe, 1, out IntPtr read) || read.ToInt64() != 1)
                return false;

            return WriteProcessMemory(_handle, address, probe, 1, out IntPtr written) && written.ToInt64() == 1;
        }
        finally
        {
            VirtualProtectEx(_handle, pageBase, (IntPtr)regionSize, old, out _);
        }
    }

    public void WriteBytes(IntPtr address, byte[] data)
    {
        if (!TryGetProtectRegion(address, data.Length, out IntPtr pageBase, out int regionSize))
            throw new MemoryAccessException($"Invalid patch region at 0x{address.ToInt64():X}.");

        if (!VirtualProtectEx(_handle, pageBase, (IntPtr)regionSize, MemoryProtection.ExecuteReadWrite, out MemoryProtection old))
            throw new MemoryAccessException($"VirtualProtectEx failed at 0x{address.ToInt64():X} (error {Marshal.GetLastWin32Error()}). Run as Administrator.");

        try
        {
            if (!WriteProcessMemory(_handle, address, data, data.Length, out IntPtr written) || written.ToInt64() != data.Length)
                throw new MemoryAccessException($"WriteProcessMemory failed at 0x{address.ToInt64():X} (error {Marshal.GetLastWin32Error()}).");
        }
        finally
        {
            VirtualProtectEx(_handle, pageBase, (IntPtr)regionSize, old, out _);
        }
    }

    private static bool TryGetProtectRegion(IntPtr address, int length, out IntPtr pageBase, out int regionSize)
    {
        pageBase = IntPtr.Zero;
        regionSize = 0;
        if (length <= 0)
            return false;

        GetSystemInfo(out SystemInfo si);
        long pageSize = si.dwPageSize;
        long start = address.ToInt64();
        long baseAddr = start & ~(pageSize - 1);
        long end = start + length;
        long regionEnd = (end + pageSize - 1) & ~(pageSize - 1);
        regionSize = (int)(regionEnd - baseAddr);
        pageBase = (IntPtr)baseAddr;
        return regionSize > 0;
    }

    public void WriteInt32(IntPtr address, int value) => WriteBytes(address, BitConverter.GetBytes(value));

    public void WriteByte(IntPtr address, byte value) => WriteBytes(address, [value]);

    public int ReadInt32(IntPtr address) => BitConverter.ToInt32(ReadBytes(address, 4), 0);

    public bool TryReadInt32(IntPtr address, out int value)
    {
        value = 0;
        try
        {
            value = ReadInt32(address);
            return true;
        }
        catch (MemoryAccessException)
        {
            return false;
        }
    }

    public bool TryReadQword(IntPtr address, out ulong value)
    {
        value = 0;
        try
        {
            value = BitConverter.ToUInt64(ReadBytes(address, 8), 0);
            return true;
        }
        catch (MemoryAccessException)
        {
            return false;
        }
    }

    internal IntPtr NativeHandle => _handle;

    /// <summary>Allocates executable memory in the target, preferring a region within +/-2GB of <paramref name="near"/>.</summary>
    public IntPtr Allocate(int size, IntPtr near)
    {
        IntPtr result = AllocateNear(near, size);
        if (result != IntPtr.Zero)
            return result;

        // Fall back to letting the OS choose any address.
        result = VirtualAllocEx(_handle, IntPtr.Zero, (IntPtr)size,
            AllocationType.Commit | AllocationType.Reserve, MemoryProtection.ExecuteReadWrite);

        if (result == IntPtr.Zero)
            throw new MemoryAccessException($"VirtualAllocEx failed (error {Marshal.GetLastWin32Error()}).");
        return result;
    }

    private IntPtr AllocateNear(IntPtr near, int size)
    {
        GetSystemInfo(out SystemInfo si);
        long granularity = si.dwAllocationGranularity;
        long target = near.ToInt64();
        const long range = 0x6000_0000; // stay comfortably inside the 2GB rel32 window

        // Probe upward then downward in allocation-granularity steps.
        for (long offset = granularity; offset < range; offset += granularity)
        {
            foreach (long candidate in new[] { target + offset, target - offset })
            {
                if (candidate <= 0)
                    continue;

                IntPtr alloc = VirtualAllocEx(_handle, (IntPtr)candidate, (IntPtr)size,
                    AllocationType.Commit | AllocationType.Reserve, MemoryProtection.ExecuteReadWrite);

                if (alloc != IntPtr.Zero)
                    return alloc;
            }
        }
        return IntPtr.Zero;
    }

    public void Free(IntPtr address)
    {
        if (address != IntPtr.Zero)
            VirtualFreeEx(_handle, address, IntPtr.Zero, MEM_RELEASE);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        if (_handle != IntPtr.Zero)
        {
            CloseHandle(_handle);
            _handle = IntPtr.Zero;
        }
    }
}

public sealed class MemoryAccessException : Exception
{
    public MemoryAccessException(string message) : base(message) { }
}

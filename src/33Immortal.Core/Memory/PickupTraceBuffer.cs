namespace Immortal33.Core.Memory;

/// <summary>
/// Ring buffer in the target process for pickup trace entries.
/// Header: [0] writeCount, [4] maxEntries, [8] inHook guard. Entries start at offset 16, 20 bytes each.
/// </summary>
public sealed class PickupTraceBuffer
{
    public const int WriteCountOffset = 0;
    public const int MaxEntriesOffset = 4;
    public const int InHookOffset = 8;
    public const int EntriesOffset = 16;
    public const int EntrySize = 20;
    public const int MaxEntries = 512;

    private readonly GameProcess _process;

    public IntPtr Address { get; }

    public PickupTraceBuffer(GameProcess process)
    {
        _process = process;
        int size = EntriesOffset + MaxEntries * EntrySize;
        Address = process.Allocate(size, process.ModuleBase);
        _process.WriteBytes(Address, new byte[size]);
        _process.WriteInt32(Address + MaxEntriesOffset, MaxEntries);
    }

    public void Reset()
    {
        _process.WriteInt32(Address + WriteCountOffset, 0);
    }

    public int ReadWriteCount()
    {
        byte[] b = _process.ReadBytes(Address + WriteCountOffset, 4);
        return BitConverter.ToInt32(b, 0);
    }

    public IReadOnlyList<PickupTraceEntry> ReadAll()
    {
        int count = Math.Min(ReadWriteCount(), MaxEntries);
        var list = new List<PickupTraceEntry>(count);
        for (int i = 0; i < count; i++)
            list.Add(ReadEntry(i));
        return list;
    }

    public PickupTraceEntry ReadEntry(int index)
    {
        IntPtr p = Address + EntriesOffset + index * EntrySize;
        byte[] b = _process.ReadBytes(p, EntrySize);
        return new PickupTraceEntry(
            BitConverter.ToInt32(b, 0),
            BitConverter.ToInt64(b, 4),
            BitConverter.ToInt32(b, 12),
            BitConverter.ToUInt32(b, 16));
    }

    public void Free() => _process.Free(Address);
}

public readonly record struct PickupTraceEntry(int SiteIndex, long Rcx, int AmountInt, uint Xmm6Bits);

namespace Immortal33.Core.Memory;

/// <summary>
/// Shared config page inside the game process.
/// [0] attackMultiplier, [4] resourceMultiplier, [8] damageHits, [12] resourceCalls,
/// [16] resourceMinPickup, [20] resourceScaledHits, [24] resourceMaxPickup,
/// [28] allowedRcxCount, [32..56] allowedRcx[4], [64] skippedWrongSlot, [68] inHook guard.
/// </summary>
public sealed class ConfigPage
{
    public const int AttackMultiplierOffset = 0;
    public const int ResourceMultiplierOffset = 4;
    public const int DamageHitCounterOffset = 8;
    public const int ResourceHitCounterOffset = 12;
    public const int ResourceMinPickupOffset = 16;
    public const int ResourceScaledHitCounterOffset = 20;
    public const int ResourceMaxPickupOffset = 24;
    public const int AllowedRcxCountOffset = 28;
    public const int AllowedRcx0Offset = 32;
    public const int AllowedRcx1Offset = 40;
    public const int AllowedRcx2Offset = 48;
    public const int AllowedRcx3Offset = 56;
    public const int SkippedWrongSlotOffset = 64;
    public const int InHookGuardOffset = 68;
    public const int MaxAllowedRcx = 4;

    private const int Size = 128;

    public const int DefaultResourceMinPickup = 1;
    public const int DefaultResourceMaxPickup = 15;

    private readonly GameProcess _process;

    public IntPtr Address { get; }

    public ConfigPage(GameProcess process)
    {
        _process = process;
        Address = process.Allocate(Size, process.ModuleBase);
        _process.WriteBytes(Address, new byte[Size]);
        SetAttackMultiplier(1);
        SetResourceMultiplier(1);
        SetResourceMinPickup(DefaultResourceMinPickup);
        SetResourceMaxPickup(DefaultResourceMaxPickup);
        SetAllowedRcxSlots([]);
        ResetHitCounters();
    }

    public void SetAttackMultiplier(int value) =>
        _process.WriteInt32(Address + AttackMultiplierOffset, Math.Max(1, value));

    public void SetResourceMultiplier(int value) =>
        _process.WriteInt32(Address + ResourceMultiplierOffset, Math.Max(1, value));

    public void SetResourceMinPickup(int value) =>
        _process.WriteInt32(Address + ResourceMinPickupOffset, Math.Max(1, value));

    public void SetResourceMaxPickup(int value) =>
        _process.WriteInt32(Address + ResourceMaxPickupOffset, Math.Max(1, value));

    public void SetAllowedRcxSlots(IReadOnlyList<long> slots)
    {
        int count = Math.Min(slots.Count, MaxAllowedRcx);
        _process.WriteInt32(Address + AllowedRcxCountOffset, count);
        long[] padded = new long[MaxAllowedRcx];
        for (int i = 0; i < count; i++)
            padded[i] = slots[i];

        _process.WriteBytes(Address + AllowedRcx0Offset, BitConverter.GetBytes(padded[0]));
        _process.WriteBytes(Address + AllowedRcx1Offset, BitConverter.GetBytes(padded[1]));
        _process.WriteBytes(Address + AllowedRcx2Offset, BitConverter.GetBytes(padded[2]));
        _process.WriteBytes(Address + AllowedRcx3Offset, BitConverter.GetBytes(padded[3]));
    }

    public void ResetHitCounters()
    {
        _process.WriteInt32(Address + DamageHitCounterOffset, 0);
        _process.WriteInt32(Address + ResourceHitCounterOffset, 0);
        _process.WriteInt32(Address + ResourceScaledHitCounterOffset, 0);
        _process.WriteInt32(Address + SkippedWrongSlotOffset, 0);
    }

    public int ReadDamageHits() => ReadInt32(DamageHitCounterOffset);
    public int ReadResourceHits() => ReadInt32(ResourceHitCounterOffset);
    public int ReadResourceScaledHits() => ReadInt32(ResourceScaledHitCounterOffset);
    public int ReadSkippedWrongSlot() => ReadInt32(SkippedWrongSlotOffset);

    private int ReadInt32(int offset)
    {
        byte[] bytes = _process.ReadBytes(Address + offset, 4);
        return BitConverter.ToInt32(bytes, 0);
    }

    public void Free() => _process.Free(Address);
}

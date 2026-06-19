namespace Immortal33.Core.Memory;

/// <summary>
/// Layout of the shared currency-store epilogue hooked for loot/trace.
/// movups [rax+rcx], xmm6 (4) + movaps xmm6,[rsp+30h] (5) + add rsp / pop / ret.
/// </summary>
internal static class CurrencyPickupHookLayout
{
    public const int MovupsLength = 4;
    public const int ReloadLength = 5;
    public const int EpilogueLength = 9;
    public const int ReturnOffset = 9;

    /// <summary>Trace hooks after movups so the store always runs in original game code.</summary>
    public const int TraceHookOffset = MovupsLength;
    public const int TraceHookLength = ReloadLength;

    /// <summary>Loot hooks before the store so xmm6 can be scaled.</summary>
    public const int LootHookOffset = 0;
    public const int LootHookLength = EpilogueLength;

    public static readonly byte[] MovupsStore =
    [
        0x0F, 0x11, 0x34, 0x08
    ];

    public static readonly byte[] MovapsReload =
    [
        0x0F, 0x28, 0x74, 0x24, 0x30
    ];

    /// <summary>movups xmm6,[rsp+30h] — tolerates stack alignment issues in a code cave.</summary>
    public static readonly byte[] MovupsReload =
    [
        0x0F, 0x10, 0x74, 0x24, 0x30
    ];

    public static readonly byte[] FullPrologue =
    [
        0x0F, 0x11, 0x34, 0x08,
        0x0F, 0x28, 0x74, 0x24, 0x30
    ];
}

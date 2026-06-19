namespace Immortal33.Core.Memory;

/// <summary>
/// Restores currency pickup sites if a trace/trainer session was interrupted while hooks were active.
/// </summary>
public static class PickupHookRestore
{
    public static int RestoreAll(GameProcess process, PatternEntry pattern)
    {
        int restored = 0;
        foreach (string aob in pattern.AllSignatures())
        {
            PatternScanner.ScanResult result = PatternScanner.Scan(process, aob);
            if (!result.Found)
                continue;

            IntPtr traceHook = result.Address + CurrencyPickupHookLayout.TraceHookOffset;
            byte[] traceByte = process.ReadBytes(traceHook, 1);
            if (traceByte[0] == 0xE9)
            {
                process.WriteBytes(traceHook, CurrencyPickupHookLayout.MovapsReload);
                restored++;
                Console.WriteLine($"Restored trace hook at 0x{traceHook.ToInt64():X}");
            }

            byte[] lootByte = process.ReadBytes(result.Address, 1);
            if (lootByte[0] == 0xE9)
            {
                process.WriteBytes(result.Address, CurrencyPickupHookLayout.FullPrologue);
                restored++;
                Console.WriteLine($"Restored loot hook at 0x{result.Address.ToInt64():X}");
            }
        }

        return restored;
    }
}

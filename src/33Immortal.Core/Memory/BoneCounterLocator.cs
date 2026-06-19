namespace Immortal33.Core.Memory;

/// <summary>Finds the live bone counter address via interactive memory scan.</summary>
public static class BoneCounterLocator
{
    public static IntPtr Locate(GameProcess process)
    {
        Console.WriteLine();
        Console.WriteLine("=== Bone counter scan (safe — read-only, no hooks) ===");
        Console.WriteLine("Use the skull/bone count in the bottom-right UI.");
        Console.WriteLine("If you have 0 bones, pick up or buy some first (scanning for 0 finds too many addresses).");
        Console.WriteLine();

        Console.Write("Current bone count: ");
        int value = int.Parse(Console.ReadLine()!.Trim());
        if (value < 0)
            throw new InvalidOperationException("Bone count must be >= 0.");

        Console.WriteLine("Scanning memory (may take 10-30 seconds)...");
        List<IntPtr> hits = MemoryRegionScanner.ScanInt32(process, value);
        Console.WriteLine($"Found {hits.Count} candidate address(es).");

        if (hits.Count == 0)
            throw new InvalidOperationException("No matches — check the bone count and try again.");

        while (hits.Count > 1)
        {
            Console.WriteLine();
            Console.WriteLine("Pick up ONE bone stack from the ground, wait for the UI to update.");
            Console.Write("New bone count: ");
            int next = int.Parse(Console.ReadLine()!.Trim());
            if (next <= value)
            {
                Console.WriteLine("Count must increase. Try again.");
                continue;
            }

            hits = hits.Where(a =>
            {
                try { return process.ReadInt32(a) == next; }
                catch (MemoryAccessException) { return false; }
            }).ToList();

            Console.WriteLine($"Narrowed to {hits.Count} match(es).");
            value = next;

            if (hits.Count == 0)
                throw new InvalidOperationException("Lost the bone counter — restart Trace and rescan.");
        }

        IntPtr addr = hits[0];
        Console.WriteLine($"Bone counter address: 0x{addr.ToInt64():X}");
        Console.WriteLine();
        return addr;
    }
}

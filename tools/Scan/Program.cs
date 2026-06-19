using System.Text.Json;
using Immortal33.Core.Memory;

if (args.Length >= 2 && args[0] == "--pid" && int.TryParse(args[1], out int pid))
{
    RunLiveScan(pid);
    return 0;
}

RunDiskScan();
return 0;

static string ResolvePatternPath()
{
    string[] candidates =
    [
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "patterns", "steam_1.0.json")),
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "patterns", "steam_1.0.json")),
        @"C:\Users\Admin\Desktop\Projects\33Immortal\patterns\steam_1.0.json",
    ];

    foreach (string path in candidates)
    {
        if (File.Exists(path))
            return path;
    }

    throw new FileNotFoundException("Could not locate patterns/steam_1.0.json");
}

static void RunLiveScan(int pid)
{
    using GameProcess? proc = GameProcess.Attach(pid);
    if (proc is null)
    {
        Console.WriteLine($"Failed to attach to PID {pid}. Is the game running? Try running as Administrator.");
        return;
    }

    string patternPath = ResolvePatternPath();
    PatternSet patterns = PatternLibrary.Load(patternPath);

    Console.WriteLine($"=== Live scan PID {proc.ProcessId} ===");
    Console.WriteLine($"GameAssembly base 0x{proc.ModuleBase.ToInt64():X}, size 0x{proc.ModuleSize:X}");
    Console.WriteLine();

    foreach (var (name, entry) in patterns.Patterns.OrderBy(p => p.Key))
    {
        int total = 0;
        IntPtr first = IntPtr.Zero;
        foreach (string sig in entry.AllSignatures())
        {
            PatternScanner.ScanResult result = PatternScanner.Scan(proc, sig);
            if (!result.Found)
                continue;

            total += result.MatchCount;
            if (first == IntPtr.Zero)
                first = result.Address;
        }

        string addr = first == IntPtr.Zero ? "—" : $"0x{first.ToInt64():X}";
        Console.WriteLine($"{name,-22} status={entry.Status,-8} matches={total,3} first={addr}");
    }
}

static void RunDiskScan()
{
    const string dll = @"C:\Program Files (x86)\Steam\steamapps\common\33 Immortals\GameAssembly.dll";
    byte[] mod = File.ReadAllBytes(dll);

    string[] damageCandidates =
    [
        "48 8B 40 18 EB 03 48 8B C7 0F 57 C0 0F 57 C9 F3 48 0F 2A C0 F3 0F 59 05",
        "48 8B 40 18 EB 03 48 8B C3 48 C1 F8 10 89 47 50",
        "48 8B 40 18 EB 03 48 8B C3 48 C1 F8 10 0F 57 C0",
        "48 8B 40 18 EB 03 48 8B C7 0F 57 C0 0F 57 C9",
        "48 8B 40 18 EB 03 48 8B C5 49 3B C6",
        "48 8B 40 18 EB 03 48 8B C7 48 8B 5C 24 40",
        "48 8B 40 18 EB 03 49 8B C6 48 0F AF 46 40",
        "48 8B 40 18 EB 03 49 8B C6",
    ];

    Console.WriteLine("=== Damage pattern uniqueness (disk scan) ===");
    foreach (string p in damageCandidates)
    {
        int count = CountPattern(mod, p);
        Console.WriteLine($"count={count}  {p[..Math.Min(60, p.Length)]}...");
    }

    Console.WriteLine("\n=== mulss after stat read (partial EB 03) ===");
    byte[] partial = [0x48, 0x8B, 0x40, 0x18, 0xEB, 0x03];
    for (int i = 0; i <= mod.Length - 40; i++)
    {
        if (!mod.AsSpan(i, partial.Length).SequenceEqual(partial)) continue;
        for (int t = i + 6; t < i + 30 && t + 3 < mod.Length; t++)
        {
            if (mod[t] == 0xF3 && mod[t + 1] == 0x0F && mod[t + 2] == 0x59)
            {
                Console.WriteLine($"0x{i:X}: mulss at +{t - i}: {BitConverter.ToString(mod, i, Math.Min(40, mod.Length - i))}");
                break;
            }
        }
    }

    Console.WriteLine("\n=== Loot patterns (disk) ===");
    string[] loot =
    [
        "0F 11 34 08 0F 28 74 24 30 48 83 C4 40 5F C3 48 8D 0D AC F6 4D 05 E8 CF 7B 31 00",
        "0F 11 34 08 0F 28 74 24 30 48 83 C4 40 5F C3 48 8D 0D 7C E8 4D 05 E8 9F 6D 31 00",
        "0F 11 34 08 0F 28 74 24 30 48 83 C4 40 5F C3 48 8D 0D 2C 89 4D 05 E8 4F 0E 31 00",
        "0F 11 34 08 0F 28 74 24 30 48 83 C4 40 5F C3 48 8D 0D 2C 86 4D 05 E8 4F 0B 31 00",
        "0F 11 34 08 0F 28 74 24 30 48 83 C4 40 5F C3 48 8D 0D 1C 7B 4D 05 E8 3F 00 31 00",
        "0F 11 34 08 0F 28 74 24 30 48 83 C4 40 5F C3 48 8D 0D DC 5F 4D 05 E8 FF E4 30 00",
    ];
    foreach (string p in loot)
        Console.WriteLine($"count={CountPattern(mod, p)}  tail={p.Substring(Math.Max(0, p.Length - 24))}");
}

static int CountPattern(byte[] data, string aob)
{
    string[] parts = aob.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    int count = 0;
    for (int i = 0; i <= data.Length - parts.Length; i++)
    {
        bool ok = true;
        for (int j = 0; j < parts.Length; j++)
        {
            if (parts[j] is "*" or "??") continue;
            if (data[i + j] != Convert.ToByte(parts[j], 16)) { ok = false; break; }
        }
        if (ok) count++;
    }
    return count;
}

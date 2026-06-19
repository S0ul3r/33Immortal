using Immortal33.Core.Memory;

static int ParsePid(string[] args)
{
    for (int i = 0; i < args.Length - 1; i++)
    {
        if (args[i] is "--pid" or "-p")
            return int.Parse(args[i + 1]);
    }

    return 0;
}

static int ParseWaitSeconds(string[] args)
{
    for (int i = 0; i < args.Length - 1; i++)
    {
        if (args[i] is "--wait" or "-w")
            return int.Parse(args[i + 1]);
    }

    return 30;
}

static IntPtr? ParseBoneAddress(string[] args)
{
    for (int i = 0; i < args.Length - 1; i++)
    {
        if (args[i] is "--bones-at" or "-b")
        {
            string raw = args[i + 1].Trim();
            if (raw.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                raw = raw[2..];
            return (IntPtr)Convert.ToInt64(raw, 16);
        }
    }

    return null;
}

string patternPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "patterns", "steam_1.0.json"));
if (!File.Exists(patternPath))
    patternPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "patterns", "steam_1.0.json"));
if (!File.Exists(patternPath))
    throw new FileNotFoundException($"Pattern file not found. Tried: {patternPath}");

int pid = ParsePid(args);
if (pid == 0)
{
    var proc = System.Diagnostics.Process.GetProcessesByName(GameProcess.DefaultProcessName).FirstOrDefault();
    if (proc is null)
    {
        Console.WriteLine("Game not running.");
        Console.WriteLine("Usage: Trace --pid <pid> [--wait seconds] [--export]");
        Console.WriteLine("       Trace --pid <pid> --bones-at 0xADDR   (skip bone scan if already known)");
        Console.WriteLine("       Trace --pid <pid> --restore   (remove old code hooks from earlier runs)");
        return 1;
    }

    pid = proc.Id;
}

PatternSet patterns = PatternLibrary.Load(patternPath);
PatternEntry entry = patterns.Get("CurrencyOnPickup");

using GameProcess? process = GameProcess.Attach(pid);
if (process is null)
{
    Console.WriteLine($"Failed to attach to PID {pid}. Run as Administrator.");
    return 1;
}

Console.WriteLine($"Attached PID {pid}, base 0x{process.ModuleBase.ToInt64():X}");

if (args.Contains("--restore"))
{
    int n = PickupHookRestore.RestoreAll(process, entry);
    Console.WriteLine(n > 0
        ? $"Restored {n} hooked site(s). Restart the game if it is still unresponsive."
        : "No active hooks found at pickup sites.");
    return 0;
}

var sites = PickupPollTrace.ResolveSites(process, entry);
if (sites.Count == 0)
{
    Console.WriteLine("No pickup sites found in GameAssembly.dll.");
    return 1;
}

Console.WriteLine($"Resolved {sites.Count} pickup site(s) for register sampling:");
foreach ((IntPtr addr, int idx) in sites)
    Console.WriteLine($"  site {idx} @ 0x{addr.ToInt64():X}");

IntPtr boneAddress = ParseBoneAddress(args) ?? BoneCounterLocator.Locate(process);

int waitSec = ParseWaitSeconds(args);
using var cts = new CancellationTokenSource();

Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    Console.WriteLine("\nStopping trace...");
    cts.Cancel();
};

Console.WriteLine();
Console.WriteLine("Passive trace active — no debugger, no code patches.");
Console.WriteLine($"Play for {waitSec}s and pick up BONE STACKS from the ground (skull piles, 1-5).");
Console.WriteLine("Avoid relying on XP orb pickups for this step.");
Console.WriteLine("Press Enter to dump early, or wait for timer...");
Console.WriteLine();

_ = Task.Run(() =>
{
    try { Console.ReadLine(); } catch { /* ignored */ }
    cts.Cancel();
});

var trace = new PickupPollTrace(process, sites, boneAddress);
var progress = Task.Run(async () =>
{
    int last = 0;
    for (int i = 0; i < waitSec && !cts.IsCancellationRequested; i++)
    {
        await Task.Delay(TimeSpan.FromSeconds(1), cts.Token);
        int live = trace.Entries.Count;
        if (live > last)
        {
            Console.WriteLine($"  ... {i + 1}s: {live} register sample(s) logged");
            last = live;
        }
    }
}, cts.Token);

try
{
    await trace.RunAsync(TimeSpan.FromSeconds(waitSec), cts.Token);
}
catch (OperationCanceledException)
{
    Console.WriteLine("Early dump requested.");
}

try { await progress; } catch (OperationCanceledException) { }

var entries = trace.Entries;
Console.WriteLine($"\n=== {entries.Count} trace entries ===\n");

if (entries.Count == 0)
{
    Console.WriteLine("No pickup samples captured.");
    Console.WriteLine("Pick up bone stacks from the ground during the window (not XP orbs).");
    Console.WriteLine("If bones UI did not change, redo the bone counter scan.");
    return 0;
}

var grouped = entries
    .GroupBy(e => (e.SiteIndex, e.Rcx))
    .OrderBy(g => g.Key.SiteIndex)
    .ThenBy(g => g.Key.Rcx);

Console.WriteLine($"{"Site",4} {"RCX",12} {"Count",6} {"Amounts (int)",-40} {"SampleBits",12}");
Console.WriteLine(new string('-', 80));

foreach (var g in grouped)
{
    var amounts = g.Select(e => e.AmountInt).Distinct().OrderBy(x => x).Take(12);
    uint sampleBits = g.First().Xmm6Bits;
    Console.WriteLine($"{g.Key.SiteIndex,4} 0x{g.Key.Rcx:X8} {g.Count(),6} {string.Join(", ", amounts),-40} 0x{sampleBits:X8}");
}

Console.WriteLine("\n=== Suggested bone whitelist (rcx with amount 1-5, count>=1) ===");
var boneCandidates = grouped
    .Where(g => g.Any(e => e.AmountInt is >= 1 and <= 5))
    .Where(g => !g.Any(e => e.AmountInt > 50))
    .Select(g => g.Key)
    .Take(8)
    .ToList();

foreach ((int site, long rcx) in boneCandidates)
    Console.WriteLine($"  site={site} rcx=0x{rcx:X} (decimal {rcx})");

if (boneCandidates.Count > 0 && args.Contains("--export"))
{
    string exportPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "patterns", "trace_export.txt"));
    var lines = boneCandidates.Select(k => k.Rcx.ToString()).Distinct().Take(4).ToList();
    File.WriteAllLines(exportPath, lines);
    Console.WriteLine($"\nExported {lines.Count} rcx value(s) to {exportPath}");
    Console.WriteLine("Add to patterns/steam_1.0.json as allowedRcx: [ ... ]");
}

return 0;

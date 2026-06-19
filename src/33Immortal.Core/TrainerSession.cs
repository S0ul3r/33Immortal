using Immortal33.Core.Features;
using Immortal33.Core.Memory;

namespace Immortal33.Core;

/// <summary>
/// Top-level entry point for the Core library: attaches to the game, allocates the config page,
/// resolves all features, and guarantees every hook is removed on detach/dispose.
/// </summary>
public sealed class TrainerSession : IDisposable
{
    private readonly GameProcess _process;
    private readonly HookManager _hooks;
    private readonly ConfigPage _config;

    public PatternSet Patterns { get; }
    public int ProcessId => _process.ProcessId;
    public IntPtr ModuleBase => _process.ModuleBase;
    public bool IsAlive => _process.IsAlive;

    public DamageMultiplierFeature DamageMultiplier { get; }
    public ResourceMultiplierFeature ResourceMultiplier { get; }
    public QuestFeatCompleteFeature QuestFeatComplete { get; }
    public WeaponResourceFeature WeaponResource { get; }

    public IReadOnlyList<FeatureBase> Features { get; }

    public int DamageHitCount => _config.ReadDamageHits();
    public int ResourceHitCount => _config.ReadResourceHits();
    public int ResourceScaledHitCount => _config.ReadResourceScaledHits();

    public void ResetHitCounters() => _config.ResetHitCounters();

    public FeatSaveChunkService.SetFeatLevelResult SetFeatLevel(int currentLevel, int targetLevel) =>
        FeatSaveChunkService.SetFeatLevel(_process, currentLevel, targetLevel);

    private TrainerSession(GameProcess process, PatternSet patterns)
    {
        _process = process;
        Patterns = patterns;
        _hooks = new HookManager(process);
        _config = new ConfigPage(process);

        PatternEntry lootPattern = patterns.Get("CurrencyOnPickup");

        DamageMultiplier = new DamageMultiplierFeature(process, _hooks, _config, patterns.Get("InfiniteStats"));
        ResourceMultiplier = new ResourceMultiplierFeature(process, _hooks, _config, lootPattern);
        QuestFeatComplete = new QuestFeatCompleteFeature(process, _hooks, _config, patterns.Get("QuestFeatComplete"));
        WeaponResource = new WeaponResourceFeature(process, _hooks, _config, patterns.Get("InfWeaponResource"));

        Features = new FeatureBase[] { DamageMultiplier, ResourceMultiplier, QuestFeatComplete, WeaponResource };
        foreach (FeatureBase f in Features)
            f.Resolve();
    }

    /// <summary>Attaches to the running game. Returns null if the game is not running.</summary>
    public static TrainerSession? Attach(PatternSet patterns, string processName = GameProcess.DefaultProcessName)
    {
        GameProcess? process = GameProcess.Attach(processName);
        return process is null ? null : new TrainerSession(process, patterns);
    }

    /// <summary>Attaches to a specific process id (e.g. when the user supplies a PID).</summary>
    public static TrainerSession? AttachByPid(PatternSet patterns, int pid)
    {
        GameProcess? process = GameProcess.Attach(pid);
        return process is null ? null : new TrainerSession(process, patterns);
    }

    /// <summary>Removes all hooks, frees the config page, and closes the process handle.</summary>
    public void Dispose()
    {
        try
        {
            foreach (FeatureBase f in Features)
            {
                try { f.Disable(); } catch { /* game may have exited */ }
            }
            try { _hooks.RemoveAll(); } catch { /* best effort */ }
            try { _config.Free(); } catch { /* best effort */ }
        }
        finally
        {
            _process.Dispose();
        }
    }
}

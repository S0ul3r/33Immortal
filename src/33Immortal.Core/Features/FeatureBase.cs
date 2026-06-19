using Immortal33.Core.Memory;

namespace Immortal33.Core.Features;

public enum FeatureStatus
{
    Unavailable,
    Ready,
    Active,
    PatternMissing,
    Error
}

/// <summary>
/// Base class for a trainer feature backed by one or more code-cave hooks.
/// </summary>
public abstract class FeatureBase
{
    protected GameProcess Process { get; }
    protected HookManager Hooks { get; }
    protected ConfigPage Config { get; }
    protected PatternEntry Pattern { get; }

    private readonly List<InjectedHook> _hooks = new();

    public abstract string Name { get; }
    public string? Description => Pattern.Description;
    public FeatureStatus Status { get; protected set; } = FeatureStatus.Unavailable;
    public string? StatusDetail { get; protected set; }

    protected List<IntPtr> ResolvedAddresses { get; } = new();

    /// <summary>Primary resolved address (first site), or zero if none.</summary>
    public IntPtr InjectAddress => ResolvedAddresses.Count > 0 ? ResolvedAddresses[0] : IntPtr.Zero;

    public int HookSiteCount => ResolvedAddresses.Count;

    public int InstalledHookCount => _hooks.Count(h => h.Installed);

    public bool IsActive => _hooks.Exists(h => h.Installed);

    protected FeatureBase(GameProcess process, HookManager hooks, ConfigPage config, PatternEntry pattern)
    {
        Process = process;
        Hooks = hooks;
        Config = config;
        Pattern = pattern;
    }

    public virtual void Resolve()
    {
        ResolvedAddresses.Clear();

        if (!Pattern.IsPresent)
        {
            Status = FeatureStatus.PatternMissing;
            StatusDetail = "Pattern marked broken for this build. Re-scan with Cheat Engine.";
            return;
        }

        try
        {
            if (!TryResolvePattern(Pattern.Aob, out IntPtr address, out string? error))
            {
                Status = FeatureStatus.PatternMissing;
                StatusDetail = error;
                return;
            }

            ResolvedAddresses.Add(address);
            Status = FeatureStatus.Ready;
            StatusDetail = FormatReadyDetail();
        }
        catch (Exception ex)
        {
            Status = FeatureStatus.Error;
            StatusDetail = ex.Message;
        }
    }

    protected bool TryResolvePattern(string aob, out IntPtr address, out string? error)
    {
        address = IntPtr.Zero;
        PatternScanner.ScanResult result = PatternScanner.Scan(Process, aob);
        if (!result.Found)
        {
            error = "Signature not found in the running game.";
            return false;
        }

        if (!result.IsUnique)
        {
            error = "Signature is not unique; refusing to hook to avoid a crash.";
            return false;
        }

        address = result.Address;
        error = null;
        return true;
    }

    protected void FilterPatchableSites(int patchLength)
    {
        for (int i = ResolvedAddresses.Count - 1; i >= 0; i--)
        {
            if (!Process.CanPatch(ResolvedAddresses[i], patchLength))
                ResolvedAddresses.RemoveAt(i);
        }
    }

    protected virtual string FormatReadyDetail()
    {
        if (ResolvedAddresses.Count == 1)
            return $"Resolved at 0x{ResolvedAddresses[0].ToInt64():X}";
        return $"Resolved {ResolvedAddresses.Count} sites";
    }

    public virtual void Enable()
    {
        if (IsActive)
            return;
        if (Status != FeatureStatus.Ready)
            throw new InvalidOperationException($"Feature '{Name}' is not ready (status: {Status}).");

        int patchLength = Pattern.OverwriteBytes > 0 ? Pattern.OverwriteBytes : GuessPatchLength();
        var skipped = new List<string>();

        try
        {
            foreach (IntPtr address in ResolvedAddresses)
            {
                if (!Process.CanPatch(address, patchLength))
                {
                    skipped.Add($"0x{address.ToInt64():X}");
                    continue;
                }

                try
                {
                    _hooks.Add(BuildHook(address));
                }
                catch (MemoryAccessException ex)
                {
                    skipped.Add($"0x{address.ToInt64():X}");
                    StatusDetail = ex.Message;
                }
            }

            if (_hooks.Count == 0)
                throw new InvalidOperationException(
                    skipped.Count > 0
                        ? $"Could not patch any hook sites (access denied). Skipped: {string.Join(", ", skipped)}"
                        : "No hook sites were patched.");

            Status = FeatureStatus.Active;
            StatusDetail = skipped.Count > 0
                ? $"Active on {_hooks.Count}/{ResolvedAddresses.Count} sites (skipped {skipped.Count})"
                : "Active";
        }
        catch (Exception ex)
        {
            Disable();
            Status = FeatureStatus.Error;
            StatusDetail = ex.Message;
            throw;
        }
    }

    private int GuessPatchLength() => Name.Contains("Loot", StringComparison.OrdinalIgnoreCase) ? 9 : 6;

    public virtual void Disable()
    {
        for (int i = _hooks.Count - 1; i >= 0; i--)
        {
            if (_hooks[i].Installed)
                _hooks[i].Remove();
        }
        _hooks.Clear();

        if (Status == FeatureStatus.Active)
            Status = FeatureStatus.Ready;
        StatusDetail = "Disabled";
    }

    protected abstract InjectedHook BuildHook(IntPtr injectAddress);
}

using Immortal33.Core.Memory;

namespace Immortal33.Core.Features;

/// <summary>
/// CE-style loot hook: run movups first, then multiply the stored dword at [rax+rcx].
/// Matches the demo / gamepass table pickup scripts (3 currency epilogue sites).
/// </summary>
public sealed class ResourceMultiplierFeature : FeatureBase
{
    private const int OverwriteBytes = CurrencyPickupHookLayout.LootHookLength;

    public override string Name => "Loot Multiplier";

    public ResourceMultiplierFeature(GameProcess process, HookManager hooks, ConfigPage config, PatternEntry pattern)
        : base(process, hooks, config, pattern) { }

    public void SetMultiplier(int multiplier) => Config.SetResourceMultiplier(multiplier);

    public override void Resolve()
    {
        ResolvedAddresses.Clear();

        if (!Pattern.IsPresent)
        {
            Status = FeatureStatus.PatternMissing;
            StatusDetail = "Pattern marked broken for this build.";
            return;
        }

        try
        {
            foreach (string aob in Pattern.AllSignatures())
            {
                if (!TryResolvePattern(aob, out IntPtr address, out _))
                    continue;
                if (!ResolvedAddresses.Contains(address))
                    ResolvedAddresses.Add(address);
            }

            if (ResolvedAddresses.Count == 0)
            {
                Status = FeatureStatus.PatternMissing;
                StatusDetail = "No pickup sites found.";
                return;
            }

            FilterPatchableSites(OverwriteBytes);
            if (ResolvedAddresses.Count == 0)
            {
                Status = FeatureStatus.PatternMissing;
                StatusDetail = "Pickup sites found but none are patchable (access denied).";
                return;
            }

            Status = FeatureStatus.Ready;
            StatusDetail = FormatReadyDetail();
        }
        catch (Exception ex)
        {
            Status = FeatureStatus.Error;
            StatusDetail = ex.Message;
        }
    }

    protected override string FormatReadyDetail() =>
        $"Resolved {ResolvedAddresses.Count} pickup site(s)";

    protected override InjectedHook BuildHook(IntPtr injectAddress)
    {
        return Hooks.Install(injectAddress, OverwriteBytes, (cave, returnTarget) =>
            BuildLootTrampoline(Config.Address.ToInt64(), cave, returnTarget));
    }

    internal static byte[] BuildLootTrampoline(long configAddress, IntPtr cave, IntPtr returnTarget)
    {
        var code = new List<byte>();

        code.AddRange(new byte[] { 0x50, 0x51, 0x53 });
        code.AddRange(CurrencyPickupHookLayout.MovupsStore);

        code.AddRange(X64.MovRegImm64(10, configAddress));
        code.AddRange(new byte[] { 0x41, 0xFF, 0x42, ConfigPage.ResourceHitCounterOffset });

        code.AddRange(new byte[] { 0x48, 0x89, 0xC2 });
        code.AddRange(new byte[] { 0x8B, 0x04, 0x0A });
        code.AddRange(new byte[] { 0x41, 0x8B, 0x5A, ConfigPage.ResourceMultiplierOffset });
        code.AddRange(new byte[] { 0x83, 0xFB, 0x01 });
        int jleSkip = code.Count;
        code.AddRange(new byte[] { 0x7E, 0x00 });
        code.AddRange(new byte[] { 0x0F, 0xAF, 0xC3 });
        code.AddRange(new byte[] { 0x89, 0x04, 0x0A });
        code.AddRange(new byte[] { 0x41, 0xFF, 0x42, ConfigPage.ResourceScaledHitCounterOffset });
        code[jleSkip + 1] = (byte)(code.Count - (jleSkip + 2));

        code.AddRange(new byte[] { 0x5B, 0x59, 0x58 });
        code.AddRange(CurrencyPickupHookLayout.MovupsReload);

        IntPtr jmpFrom = cave + code.Count;
        code.AddRange(X64.JmpRel32(jmpFrom, returnTarget));

        return code.ToArray();
    }
}

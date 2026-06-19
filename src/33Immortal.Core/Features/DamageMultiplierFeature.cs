using Immortal33.Core.Memory;

namespace Immortal33.Core.Features;

/// <summary>
/// Hooks stat-getter sites. Reads the stat from [object+18], multiplies it by the slider
/// value in-register, then continues on the non-fallback path at inject+9.
/// </summary>
public sealed class DamageMultiplierFeature : FeatureBase
{
    private const int OverwriteBytes = 6;
    private const int ReturnOffset = 9;

    public override string Name => "Damage Multiplier (Attack)";

    public DamageMultiplierFeature(GameProcess process, HookManager hooks, ConfigPage config, PatternEntry pattern)
        : base(process, hooks, config, pattern) { }

    public void SetMultiplier(int multiplier) => Config.SetAttackMultiplier(multiplier);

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
                StatusDetail = "No stat getter sites found.";
                return;
            }

            FilterPatchableSites(OverwriteBytes);
            if (ResolvedAddresses.Count == 0)
            {
                Status = FeatureStatus.PatternMissing;
                StatusDetail = "Stat sites found but none are patchable (access denied).";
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
        $"Resolved {ResolvedAddresses.Count} stat getter site(s)";

    protected override InjectedHook BuildHook(IntPtr injectAddress)
    {
        IntPtr returnTarget = injectAddress + ReturnOffset;

        return Hooks.Install(injectAddress, OverwriteBytes, (cave, _) =>
        {
            var code = new List<byte>();

            // rdx = object pointer, rax = stat value after read.
            code.AddRange(new byte[] { 0x52 });                             // push rdx
            code.AddRange(new byte[] { 0x51 });                             // push rcx
            code.AddRange(new byte[] { 0x41, 0x52 });                       // push r10
            code.AddRange(new byte[] { 0x48, 0x89, 0xC2 });                 // mov rdx,rax
            code.AddRange(X64.MovRegImm64(10, Config.Address.ToInt64()));
            code.AddRange(new byte[] { 0x41, 0xFF, 0x42, ConfigPage.DamageHitCounterOffset });

            code.AddRange(new byte[] { 0x48, 0x8B, 0x42, 0x18 });         // mov rax,[rdx+18]
            code.AddRange(new byte[] { 0x41, 0x8B, 0x0A });                 // mov ecx,[r10]
            code.AddRange(new byte[] { 0x83, 0xF9, 0x01 });                 // cmp ecx,1
            int jlePos = code.Count;
            code.AddRange(new byte[] { 0x7E, 0x00 });                       // jle skip
            code.AddRange(new byte[] { 0x0F, 0xAF, 0xC1 });                 // imul eax,ecx
            code[jlePos + 1] = (byte)(code.Count - (jlePos + 2));

            code.AddRange(new byte[] { 0x41, 0x5A });                       // pop r10
            code.AddRange(new byte[] { 0x59 });                             // pop rcx
            code.AddRange(new byte[] { 0x5A });                             // pop rdx

            IntPtr jmpFrom = cave + code.Count;
            code.AddRange(X64.JmpRel32(jmpFrom, returnTarget));

            return code.ToArray();
        });
    }
}

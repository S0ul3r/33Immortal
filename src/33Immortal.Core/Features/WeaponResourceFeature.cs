using Immortal33.Core.Memory;

namespace Immortal33.Core.Features;

/// <summary>
/// Full-game CE table: after weapon resource add, clamp r15 so it never drops below rdi.
/// </summary>
public sealed class WeaponResourceFeature : FeatureBase
{
    private const int OverwriteBytes = 8;
    private const int ReturnOffset = 8;

    public override string Name => "Infinite Weapon Resource";

    public WeaponResourceFeature(GameProcess process, HookManager hooks, ConfigPage config, PatternEntry pattern)
        : base(process, hooks, config, pattern) { }

    public override void Resolve()
    {
        ResolvedAddresses.Clear();

        if (!Pattern.IsPresent)
        {
            Status = FeatureStatus.PatternMissing;
            StatusDetail = "Pattern not available for this build.";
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

    protected override InjectedHook BuildHook(IntPtr injectAddress)
    {
        IntPtr returnTarget = injectAddress + ReturnOffset;

        return Hooks.Install(injectAddress, OverwriteBytes, (cave, _) =>
        {
            var code = new List<byte>();
            code.AddRange(new byte[] { 0x4C, 0x03, 0xBC, 0x24, 0x88, 0x00, 0x00, 0x00 }); // add r15,[rsp+88]
            code.AddRange(new byte[] { 0x49, 0x3B, 0xFF });                                     // cmp r15,rdi
            int jge = code.Count;
            code.AddRange(new byte[] { 0x7D, 0x00 });                                             // jge skip
            code.AddRange(new byte[] { 0x49, 0x8B, 0xFF });                                     // mov r15,rdi
            int skip = code.Count;
            code[jge + 1] = (byte)(skip - (jge + 2));
            code.AddRange(X64.JmpRel32(cave + code.Count, returnTarget));
            return code.ToArray();
        });
    }
}

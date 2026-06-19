using Immortal33.Core.Memory;

namespace Immortal33.Core.Features;

/// <summary>
/// CE demo table: force quest/feat progress reads to 1,000,000 when menus query progress.
/// </summary>
public sealed class QuestFeatCompleteFeature : FeatureBase
{
    private const int OverwriteBytes = 5;
    private const int ReturnOffset = 9;
    private const int ProgressValue = 1_000_000;

    public override string Name => "Instant Quest / Feat Progress";

    public QuestFeatCompleteFeature(GameProcess process, HookManager hooks, ConfigPage config, PatternEntry pattern)
        : base(process, hooks, config, pattern) { }

    protected override InjectedHook BuildHook(IntPtr injectAddress)
    {
        IntPtr returnTarget = injectAddress + ReturnOffset;

        return Hooks.Install(injectAddress, OverwriteBytes, (cave, _) =>
        {
            var code = new List<byte>();
            code.AddRange(new byte[] { 0xB8 });
            code.AddRange(BitConverter.GetBytes(ProgressValue));
            code.AddRange(new byte[] { 0x89, 0x44, 0x99, 0x20 });
            code.AddRange(new byte[] { 0x48, 0x8B, 0x5C, 0x24, 0x38 });
            code.AddRange(X64.JmpRel32(cave + code.Count, returnTarget));
            return code.ToArray();
        });
    }
}

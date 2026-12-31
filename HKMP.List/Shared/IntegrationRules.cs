using System.IO;
using Newtonsoft.Json;

namespace HKMP.List.Shared;

internal sealed class Protection
{
    internal static readonly string[] Keys = {
        "InvincibleAtBench","InvincibleInCutscene","InvincibleWhenFocusingTHK","InvincibleWhileCollectingItem",
        "InvincibleWhileDialogueActive","InvincibleWhileRoarLocked","InvincibleWhileWaking","TransitionInvincibility",
        "NonCityElevators","SmallCityElevators","LargeCityElevators"
    };
    public bool AllowPersonal = true;
    internal const int DefaultMask = 2047 & ~1;
    public int Mask = DefaultMask;
    public int LeniencyMs = 200;

    internal bool Matches(Protection other) => AllowPersonal == other.AllowPersonal &&
        Mask == other.Mask && LeniencyMs == other.LeniencyMs;
}

internal sealed class HuntRules
{
    public bool Bench, AutoTriggerBoss, IntangibleGates, RetainBosses, LeversThroughWalls;
    public bool LockAfterBossHit = true;
    internal bool TrackBossHits => IntangibleGates && LockAfterBossHit;

    internal bool Matches(HuntRules other) => Bench == other.Bench && AutoTriggerBoss == other.AutoTriggerBoss &&
        IntangibleGates == other.IntangibleGates && RetainBosses == other.RetainBosses &&
        LeversThroughWalls == other.LeversThroughWalls && LockAfterBossHit == other.LockAfterBossHit;
}

internal sealed class IntegrationRules
{
    public int Version = 1;
    public Protection Protection = new Protection();
    public HuntRules Hunt = new HuntRules();

    internal IntegrationRules Copy() => JsonConvert.DeserializeObject<IntegrationRules>(JsonConvert.SerializeObject(this));

    internal void Validate()
    {
        var p = Protection;
        if (Version != 1 || p == null || p.Mask < 0 || p.Mask > 2047 || p.LeniencyMs < 1 || p.LeniencyMs > 5000 ||
            Hunt == null)
            throw new InvalidDataException("Invalid integration rules or unsupported schema");
    }
}

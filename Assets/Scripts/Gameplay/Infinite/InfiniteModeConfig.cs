using UnityEngine;

[CreateAssetMenu(menuName = "Game/Infinite/Mode Configuration")]
public sealed class InfiniteModeConfig : ScriptableObject
{
    [Tooltip("Existing level supplies background and music only; no Classic completion rewards are granted.")]
    public LevelConfig environment;
    public InfiniteWaveCatalog catalog;
    public InfiniteDifficultyProfile difficulty;
    [Min(0), Tooltip("Base gold paid once for a successful Infinite level. Classic level rewards are separate.")]
    public int goldRewardPerLevel;
    [Tooltip("Run-only rewards. Stable IDs are used in Wave Checkpoints; never rename an issued buff ID.")]
    public RunBuffCatalog runBuffCatalog = new();
    public BattleAnomalyCatalog anomalyCatalog;
    [Tooltip("Preparation cards, in display order. Default selection is the difficulty field above.")]
    public InfiniteDifficultyProfile[] preparationProfiles = System.Array.Empty<InfiniteDifficultyProfile>();
    public bool Offers(InfiniteDifficultyProfile profile) => profile != null
        && (profile == difficulty || System.Array.IndexOf(preparationProfiles, profile) >= 0);

    public bool Validate(out string reason)
    {
        reason = null;
        if (environment == null || catalog == null || difficulty == null)
        { reason = "Assign Infinite environment, explicit wave catalog and difficulty profile."; return false; }
        if (goldRewardPerLevel < 0)
        { reason = "Infinite gold reward cannot be negative."; return false; }
        if (!difficulty.Snapshot().IsValid)
        { reason = "Infinite difficulty profile is invalid."; return false; }
        if (runBuffCatalog == null || !runBuffCatalog.Validate(out reason))
        { reason = runBuffCatalog == null ? "Run Buff catalog is missing." : reason; return false; }
        return catalog.Validate(out reason);
    }
}

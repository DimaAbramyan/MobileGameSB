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
    public InfiniteEventCatalog eventCatalog;
    public InfiniteMapRouteStyle routeStyle = new();
    public InfiniteMerchantSettings merchant = new();
    public ShipSelection shipSelection;
    [Tooltip("Allow testing nodes outside the current route without progressing the run.")]
    public bool previewOffRouteNodes = true;
    [Tooltip("Optional route settings by sector. Later sectors reuse the last asset. Empty keeps sequential battles.")]
    public InfiniteMapConfig[] sectorConfigurations = System.Array.Empty<InfiniteMapConfig>();
    [Tooltip("Preparation cards, in display order. Default selection is the difficulty field above.")]
    public InfiniteDifficultyProfile[] preparationProfiles = System.Array.Empty<InfiniteDifficultyProfile>();
    [Header("Procedural Battle Generation")]
    public bool useCompositionBlueprints;
    public WaveCompositionBlueprintCatalog compositionBlueprintCatalog;
    public WaveDifficultyCurveCatalog difficultyCurveCatalog;
    [Tooltip("Existing Wave prefab with an enabled Wave Composition. Its schedule is supplied by the saved battle plan.")]
    public GameObject compositionWavePrefab;
    [Min(0)] public int initialBudget = 8;
    [Min(0)] public int budgetGrowthPerBattle = 1;
    [Min(0f)] public float budgetMultiplier = 1f;
    [Min(0f)] public float normalBattleBudgetMultiplier = 1f;
    [Min(0f)] public float hardBattleBudgetMultiplier = 1.4f;
    [Min(0f)] public float budgetSpread = 2f;
    public InfiniteWaveCountSettings waveCountSettings = new();
    [SerializeField, Range(float.Epsilon, 1f)] private float subwaveRepetitionMultiplier = .5f;
    [SerializeField, Range(float.Epsilon, 1f)] private float maskRepetitionMultiplier = .5f;
    public float SubwaveRepetitionMultiplier => subwaveRepetitionMultiplier;
    public float MaskRepetitionMultiplier => maskRepetitionMultiplier;
    public bool Offers(InfiniteDifficultyProfile profile) => profile != null
        && (profile == difficulty || System.Array.IndexOf(preparationProfiles, profile) >= 0);

    public bool Validate(out string reason)
    {
        reason = null;
        if (environment == null || difficulty == null)
        { reason = "Assign Infinite environment and difficulty profile."; return false; }
        if (useCompositionBlueprints)
        {
            if (!WaveContentRepetition.IsValidMultiplier(SubwaveRepetitionMultiplier)
                || !WaveContentRepetition.IsValidMultiplier(MaskRepetitionMultiplier))
            { reason = "Repetition multipliers must be greater than zero and at most one."; return false; }
            if (sectorConfigurations == null || sectorConfigurations.Length == 0)
            { reason = "Procedural Infinite battles require a sector map."; return false; }
            if (difficultyCurveCatalog == null || waveCountSettings == null || compositionBlueprintCatalog == null)
            { reason = "Assign the Composition Blueprint Catalog, Difficulty Curve Catalog and Wave Count Settings."; return false; }
            if (!waveCountSettings.IsValid)
            { reason = "Wave Count Settings require positive counts and finite, nonnegative growth."; return false; }
            if (!compositionBlueprintCatalog.ValidateIdentities(out reason) || !ValidateCompositionWavePrefab(out reason))
                return false;
            if (initialBudget < 0 || budgetGrowthPerBattle < 0 || !float.IsFinite(budgetMultiplier) || budgetMultiplier < 0
                || !float.IsFinite(budgetSpread) || budgetSpread < 0
                || !float.IsFinite(normalBattleBudgetMultiplier) || normalBattleBudgetMultiplier < 0
                || !float.IsFinite(hardBattleBudgetMultiplier) || hardBattleBudgetMultiplier < 0)
            { reason = "Procedural Infinite budget values must be finite and nonnegative."; return false; }
        }
        else if (catalog == null)
        { reason = "Assign the legacy Infinite wave catalog."; return false; }
        if (goldRewardPerLevel < 0)
        { reason = "Infinite gold reward cannot be negative."; return false; }
        if (!difficulty.Snapshot().IsValid)
        { reason = "Infinite difficulty profile is invalid."; return false; }
        if (runBuffCatalog == null || !runBuffCatalog.Validate(out reason))
        { reason = runBuffCatalog == null ? "Run Buff catalog is missing." : reason; return false; }
        if (merchant?.IsValid() != true)
        { reason = "Infinite merchant settings are invalid."; return false; }
        if (sectorConfigurations != null)
            foreach (var sector in sectorConfigurations)
            {
                if (sector == null) { reason = "Assign every Infinite sector configuration."; return false; }
                if (!sector.TryValidateTopology(out reason)) return false;
                if (System.Array.Exists(sector.nodeTypes ?? System.Array.Empty<InfiniteMapNodeRule>(),
                    rule => rule.Enabled && rule.type == InfiniteMapNodeType.Event))
                {
                    if (eventCatalog == null) { reason = "Assign the Infinite event catalog."; return false; }
                    if (!eventCatalog.Validate(out reason)) return false;
                }
            }
        return useCompositionBlueprints || catalog.Validate(out reason);
    }

    internal bool ValidateCompositionWavePrefab(out string reason)
    {
        if (compositionWavePrefab == null || !compositionWavePrefab.TryGetComponent(out WaveComposition composition)
            || !composition.enabled || !compositionWavePrefab.TryGetComponent(out Wave wave) || !wave.enabled)
        {
            reason = "Assign an existing prefab with enabled Wave and Wave Composition components.";
            return false;
        }
        reason = null;
        return true;
    }
}

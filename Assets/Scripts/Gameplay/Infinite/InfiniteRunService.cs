using System;
using System.Collections.Generic;
using UnityEngine;

// Project-scoped Zenject service. Persistence and all ship state remain in WaveCheckpointService.
public sealed class InfiniteRunService
{
    private readonly InfiniteModeConfig config;
    private readonly IInfiniteLevelGenerator generator;
    private readonly IInfiniteWaveSource source;
    public InfiniteRunState Current { get; private set; }
    public InfiniteModeConfig Configuration => config;
    public event Action BetweenLevelsEntered;
    internal event Action BattleStarted;
    public event Action StateChanged;
    public delegate bool RouteActivity(InfiniteMapNode node, out string message);
    private readonly Dictionary<InfiniteMapNodeType, RouteActivity> routeActivities = new();

    // A handler returns true once the placeholder or activity has resolved and can be committed.
    public void RegisterRouteActivity(InfiniteMapNodeType type, RouteActivity resolve)
    {
        if (type is InfiniteMapNodeType.Battle or InfiniteMapNodeType.Event or InfiniteMapNodeType.Merchant or InfiniteMapNodeType.Portal)
            throw new ArgumentException("This node type has a dedicated lifecycle.", nameof(type));
        routeActivities[type] = resolve ?? throw new ArgumentNullException(nameof(resolve));
    }
    // A future reward/route UI may hold this gate and call RequestContinue when ready.
    // No UI or manual confirmation is required by the default implementation.
    public bool AutoContinueBetweenLevels { get; set; } = true;
    private bool continuationRequested, betweenAnnounced;
    private InfiniteRunState routeBeforePreview;
    internal bool IsRouteBattlePreview => routeBeforePreview != null;
    public bool CanContinue => Current?.phase == InfiniteRunPhase.BetweenLevels
        && (AutoContinueBetweenLevels || continuationRequested);
    public long CompletedLevels => Current == null ? 0 : Current.currentLevelIndex -
        (Current.phase == InfiniteRunPhase.Playing ? 1 : 0);

    public bool ContractExpired
    {
        get
        {
            if (Current?.runBuffs?.buffs == null) return false;
            foreach (var buff in Current.runBuffs.buffs)
                if (buff.contractDeadline > 0 && buff.contractDeadline <= CompletedLevels) return true;
            return false;
        }
    }

    public void RequestContinue() { if (Current?.phase == InfiniteRunPhase.BetweenLevels) continuationRequested = true; }

    public InfiniteRunService(InfiniteModeConfig config, IInfiniteLevelGenerator generator, IInfiniteWaveSource source)
    {
        this.config = config; this.generator = generator; this.source = source;
    }

    private InfiniteMapGraph GenerateSector(int seed, long index, IReadOnlyList<InfiniteSectorModifier> pending = null,
        IReadOnlyList<InfiniteEventUsage> eventHistory = null)
    {
        var configs = config.sectorConfigurations;
        if (configs == null || configs.Length == 0)
            throw new InvalidOperationException("The saved Infinite route requires a sector configuration.");
        var settings = configs[(int)Math.Min(configs.Length - 1, index - 1)];
        var parameters = pending?.Count > 0
            ? InfiniteSectorGenerationParameters.Resolve(settings, config.eventCatalog ?? settings.infiniteMode?.eventCatalog,
                config.budgetMultiplier, config.budgetSpread, pending)
            : null;
        var random = new InfiniteRandomStream(unchecked((uint)seed ^ (ulong)index * 0x9E3779B97F4A7C15UL));
        var sector = InfiniteMapGenerator.GenerateTopology(settings, unchecked((int)random.Next()), config.eventCatalog, parameters, eventHistory);
        InfiniteMapContentGenerator.PopulateAnomalies(sector, settings);
        sector.sectorIndex = index;
        return sector;
    }

    public bool TryPrepareRouteSector(out string reason)
    {
        if (Current?.pendingSectorModifiers?.Count > 0 && Current.sector?.nodes[^1].state == InfiniteMapNodeState.Completed)
        { reason = "A sector with pending modifiers must be committed through the checkpoint."; return false; }
        if (!TryStageRouteSector(out var draft, out reason)) return false;
        CommitPreparedSector(draft);
        return true;
    }

    internal bool TryStageRouteSector(out InfiniteRunState draft, out string reason)
    {
        draft = null;
        reason = null;
        if (Current?.phase != InfiniteRunPhase.BetweenLevels || Current.sector == null || Current.sectorTransitionPending)
        { reason = "Infinite is not at a route boundary."; return false; }
        if (Current.sector.nodes[^1].state != InfiniteMapNodeState.Completed) return true;
        try
        {
            draft = Current.Copy();
            draft.EnsureEventUsage();
            draft.sector = GenerateSector(Current.runSeed, checked(Current.sector.sectorIndex + 1),
                Current.pendingSectorModifiers, draft.eventUsage);
            draft.pendingSectorModifiers?.Clear();
            Current.sectorTransitionPending = true;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or OverflowException)
        { draft = null; reason = error.Message; return false; }
        return true;
    }

    internal void CommitPreparedSector(InfiniteRunState draft)
    {
        if (draft == null) return;
        Current.sector = draft.sector;
        Current.pendingSectorModifiers = draft.pendingSectorModifiers;
        Current.eventUsage = draft.eventUsage;
        Current.eventUsageVersion = draft.eventUsageVersion;
        Current.sectorTransitionPending = false;
        if (Current.sector.generationParameters != null)
            foreach (string message in Current.sector.generationParameters.diagnostics)
                Debug.LogWarning($"Infinite sector {Current.sector.sectorIndex}: {message}");
        foreach (string message in Current.sector.eventDiagnostics)
            Debug.Log($"Infinite sector {Current.sector.sectorIndex}: {message}");
    }

    internal void CancelPreparedSector()
    {
        if (Current != null) Current.sectorTransitionPending = false;
    }

    public bool TrySelectRouteNode(int id, out string message)
    {
        message = null;
        if (Current?.phase != InfiniteRunPhase.BetweenLevels || Current.sector == null || Current.activeEvent != null
            || !Current.sector.TryGetAvailable(id, out var node))
        { message = "This route node is unavailable."; return false; }
        if (node.type == InfiniteMapNodeType.Battle) return TryPrepareNextLevel(node, out message);
        if (node.type == InfiniteMapNodeType.Event)
        { message = "Event nodes require a route checkpoint transaction."; return false; }
        if (node.type == InfiniteMapNodeType.Merchant)
        { message = "Merchant nodes require a route checkpoint transaction."; return false; }
        if (node.type == InfiniteMapNodeType.Portal)
        { message = "Portal nodes require a route checkpoint transaction."; return false; }
        if (!routeActivities.TryGetValue(node.type, out var activity))
        { message = "This route activity is unavailable."; return false; }
        if (!activity(node, out message)) return false;
        Current.sector.BeginVisit(node);
        Current.sector.CompleteVisit();
        return true;
    }

    public bool TryStartNew(int seed, out string reason) => TryStartNew(seed, config?.difficulty, out reason);

    public bool TryStartNew(int seed, InfiniteDifficultyProfile profile, out string reason)
    {
        if (!TryPrepareOpeningRoute(seed, profile, out var route, out reason)
            || !TryPlanOpeningBattle(route, 0, out var run, out reason)) return false;
        ActivateOpeningBattle(run);
        return true;
    }

    internal bool TryPrepareOpeningRoute(int seed, InfiniteDifficultyProfile profile, out InfiniteRunState route, out string reason)
    {
        route = null;
        reason = null;
        if (config == null || !config.Validate(out reason))
        { reason = config == null ? "Infinite mode is not configured." : reason; return false; }
        if (!config.Offers(profile) || profile.entryMetalCost < 0 || !profile.Snapshot().IsValid)
        { reason = "Selected Infinite difficulty is unavailable or invalid."; return false; }

        var state = new InfiniteRunState { runSeed = seed, generatorVersion = generator.Version, eventUsageVersion = 1,
            difficulty = profile.Snapshot(), phase = InfiniteRunPhase.Initializing };
        try
        {
            if (config.sectorConfigurations?.Length > 0) state.sector = GenerateSector(seed, 1);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException)
        { reason = error.Message; return false; }
        route = state;
        return true;
    }

    internal bool TryPlanOpeningBattle(InfiniteRunState route, int nodeId, out InfiniteRunState run, out string reason)
    {
        run = null;
        reason = "Select the available starting battle.";
        if (route?.phase != InfiniteRunPhase.Initializing) return false;
        InfiniteMapNode node = null;
        if (route.sector != null && (!route.sector.TryGetAvailable(nodeId, out node) || node.type != InfiniteMapNodeType.Battle))
            return false;

        if (!TryGeneratePlan(route, node, 1, out var plan, out var recentBlueprintIds, out reason)) return false;
        if (!source.TryResolve(plan, out _, out reason)) return false;

        run = route.Copy();
        if (node != null) run.sector.BeginVisit(run.sector.nodes[nodeId]);
        plan.anomalyPlan = node?.anomalyPlan ?? plan.anomalyPlan;
        plan.baseGoldReward = config.goldRewardPerLevel;
        run.level = plan;
        run.recentBlueprintIds = recentBlueprintIds;
        run.phase = InfiniteRunPhase.Playing;
        reason = null;
        return true;
    }

    internal void ActivateOpeningBattle(InfiniteRunState run)
    {
        routeBeforePreview = null;
        Current = run;
        continuationRequested = betweenAnnounced = false;
        LevelLoader.SelectInfinite(config.environment, run.currentLevelIndex);
        StateChanged?.Invoke();
    }

    public bool ValidateSaved(InfiniteRunState state, out string reason)
    {
        reason = "Saved Infinite run is incompatible or incomplete.";
        if (config == null || config.environment == null || state == null || state.version != 1 || state.generatorVersion != generator.Version
            || state.currentLevelIndex < 1 || state.difficulty == null || !state.difficulty.IsValid
            || state.level == null || state.level.levelIndex != state.currentLevelIndex
            || state.level.generatorVersion != state.generatorVersion || !double.IsFinite(state.level.threatBudget)
            || state.level.baseGoldReward < 0 || state.levelMetalCollected < 0
            || !Enum.IsDefined(typeof(InfiniteRunPhase), state.phase)
            || config.runBuffCatalog == null || !config.runBuffCatalog.Validate(out _)
            || !config.runBuffCatalog.ValidateState(state.runBuffs)) return false;
        if (state.recentBlueprintIds != null && (state.recentBlueprintIds.Count > CompositionInfiniteLevelGenerator.HistoryLength
            || state.recentBlueprintIds.Exists(string.IsNullOrWhiteSpace))) return false;
        if (!InfiniteSectorGenerationParameters.ValidateModifiers(state.pendingSectorModifiers)) return false;
        if (state.eventUsageVersion is < 0 or > 1 || state.eventUsageVersion == 1 && state.eventUsage == null) return false;
        if (state.eventUsage != null)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in state.eventUsage)
                if (item == null || string.IsNullOrWhiteSpace(item.eventId) || item.count < 1 || !ids.Add(item.eventId)) return false;
        }
        if (state.battleEffects?.Exists(effect => effect == null || !effect.IsValid(state.currentLevelIndex)) == true)
            return false;
        if (state.level.anomalyPlan?.HasAnomalies == true && !state.level.anomalyPlan.IsValid()) return false;
        bool boundary = state.phase == InfiniteRunPhase.LevelCompleted || state.phase == InfiniteRunPhase.BetweenLevels;
        if (state.phase != InfiniteRunPhase.Playing && !boundary) return false;
        if (state.sector != null && !state.sector.IsValid(state.phase != InfiniteRunPhase.BetweenLevels,
            state.activeEvent?.nodeId ?? -1)) return false;
        if (state.activeEvent != null && (state.phase != InfiniteRunPhase.BetweenLevels
            || state.sector == null || (uint)state.activeEvent.nodeId >= (uint)state.sector.nodes.Length
            || config.eventCatalog == null || !state.activeEvent.IsValid(config.eventCatalog.Find(
                state.sector.nodes[state.activeEvent.nodeId].eventData?.eventId)))) return false;
        if (state.activeMerchant != null && !state.activeMerchant.IsValid(state)) return false;
        if (state.shipSelection != null && !state.shipSelection.IsCurrent(state)) return false;
        if (state.HasLevelReward && (state.phase != InfiniteRunPhase.BetweenLevels
            || !state.levelReward.IsValid(config.runBuffCatalog)))
            return false;
        var evolution = state.runBuffs?.buffs?.Find(entry => entry.id == EvolutionRunBuff.Key);
        if (evolution != null && evolution.evolutionFromLevel - 1 > state.currentLevelIndex) return false;
        if (!source.TryResolve(state.level, out _, out reason)) return false;
        if (state.currentWaveIndex < 0 || (boundary ? state.currentWaveIndex != state.level.waves.Count : state.currentWaveIndex >= state.level.waves.Count))
        { reason = "Saved Infinite wave/phase does not match the level plan."; return false; }
        reason = null;
        return true;
    }

    public bool TryRestore(InfiniteRunState state, out string reason)
    {
        if (!ValidateSaved(state, out reason)) return false;
        routeBeforePreview = null;
        Current = state.Copy();
        Current.EnsureEventUsage();
        Current.runBuffs ??= new RunBuffState();
        Current.runBuffs.version = 2;
        continuationRequested = betweenAnnounced = false;
        LevelLoader.SelectInfinite(config.environment, Current.currentLevelIndex);
        StateChanged?.Invoke();
        return true;
    }

    public bool TryCompleteWave(long level, int wave)
    {
        if (Current == null || Current.phase != InfiniteRunPhase.Playing
            || Current.currentLevelIndex != level || Current.currentWaveIndex != wave) return false;
        Current.currentWaveIndex++;
        if (Current.currentWaveIndex == Current.level.waves.Count) Current.phase = InfiniteRunPhase.LevelCompleted;
        return true;
    }

    internal void BeginBattleEffects(PlayerController player)
    {
        if (player == null || Current?.phase != InfiniteRunPhase.Playing || Current.currentWaveIndex != 0
            || Current.battleEffects == null) return;
        foreach (var effect in Current.battleEffects) effect.Begin(Current.currentLevelIndex, player);
    }

    public void EnterBetweenLevels(PlayerController player = null)
    {
        if (Current == null || betweenAnnounced || Current.phase != InfiniteRunPhase.LevelCompleted
            && Current.phase != InfiniteRunPhase.BetweenLevels) return;
        if (Current.phase == InfiniteRunPhase.LevelCompleted)
        {
            Current.sector?.CompleteVisit();
            Current.battleEffects?.RemoveAll(effect => effect.Complete(Current.currentLevelIndex, player));
        }
        Current.phase = InfiniteRunPhase.BetweenLevels;
        betweenAnnounced = true;
        BetweenLevelsEntered?.Invoke();
    }

    public bool TryPrepareNextLevel(out string reason) => TryPrepareNextLevel(null, out reason);

    internal bool TryPreviewRouteBattle(InfiniteMapNode node, out string reason)
    {
        reason = "Battle preview is unavailable.";
        return !IsRouteBattlePreview && Current?.sector != null && Current.activeEvent == null
            && node?.type == InfiniteMapNodeType.Battle && (uint)node.id < (uint)Current.sector.nodes.Length
            && ReferenceEquals(Current.sector.nodes[node.id], node) && TryPrepareNextLevel(node, out reason, preview: true);
    }

    internal void RestoreRouteAfterPreview()
    {
        if (!IsRouteBattlePreview) return;
        Current = routeBeforePreview;
        routeBeforePreview = null;
        continuationRequested = false;
        betweenAnnounced = true;
        LevelLoader.SelectInfinite(config.environment, Current.currentLevelIndex);
    }

    private bool TryPrepareNextLevel(InfiniteMapNode node, out string reason, bool preview = false)
    {
        reason = "Infinite is not at a completed level boundary.";
        if (node == null ? !CanContinue || Current.sector != null : Current.phase != InfiniteRunPhase.BetweenLevels)
            return false;
        if (ContractExpired) { reason = "Devil's Contract has expired."; return false; }
        if (Current.currentLevelIndex == long.MaxValue) return false;
        long next = Current.currentLevelIndex + 1;
        if (!TryGeneratePlan(Current, node, next, out var plan, out var recentBlueprintIds, out reason)) return false;
        if ((preview || plan.compositionVersion != 0) && !source.TryResolve(plan, out _, out reason)) return false;
        if (preview)
        {
            routeBeforePreview = Current;
            Current = Current.Copy();
        }
        else if (node != null) Current.sector.BeginVisit(node);
        Current.phase = InfiniteRunPhase.GeneratingLevel;
        plan.anomalyPlan = node?.anomalyPlan ?? plan.anomalyPlan;
        plan.baseGoldReward = config.goldRewardPerLevel;
        Current.level = plan;
        Current.recentBlueprintIds = recentBlueprintIds;
        Current.levelMetalCollected = 0;
        Current.levelReward = null;
        Current.currentLevelIndex = next;
        Current.currentWaveIndex = 0;
        Current.runBuffs?.ResetBattleCounters();
        Current.phase = InfiniteRunPhase.Playing;
        continuationRequested = betweenAnnounced = false;
        LevelLoader.SelectInfinite(config.environment, next);
        BattleStarted?.Invoke();
        reason = null;
        return true;
    }

    private bool TryGeneratePlan(InfiniteRunState run, InfiniteMapNode node, long levelIndex,
        out InfiniteLevelPlan plan, out List<string> recentBlueprintIds, out string reason)
    {
        plan = null;
        recentBlueprintIds = null;
        reason = null;
        try
        {
            if (config.useCompositionBlueprints)
            {
                if (!config.Validate(out reason)) return false;
                plan = CompositionInfiniteLevelGenerator.Generate(config, run, node, levelIndex, out recentBlueprintIds);
            }
            else
            {
                plan = generator.Generate(node?.battleSeed ?? run.runSeed, levelIndex, run.difficulty, config.catalog);
                recentBlueprintIds = new List<string>();
            }
            return true;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or OverflowException)
        {
            reason = error.Message;
            return false;
        }
    }

    public bool TryGetWaves(out List<UnityEngine.GameObject> waves, out string reason)
        => source.TryResolve(Current?.level, out waves, out reason);

    public void ConfigureWave(GameObject instance, int index) => source.ConfigureInstance(instance, Current.level, index);

    public void Finish(bool abandoned)
    {
        if (Current != null && Current.phase != InfiniteRunPhase.RunAbandoned && Current.phase != InfiniteRunPhase.RunDefeated)
        {
            Current.phase = abandoned ? InfiniteRunPhase.RunAbandoned : InfiniteRunPhase.RunDefeated;
            Current.activeEvent = null;
            Current.battleEffects?.Clear();
            Current.pendingSectorModifiers?.Clear();
            Current.runBuffs = new RunBuffState();
            StateChanged?.Invoke();
        }
    }
}

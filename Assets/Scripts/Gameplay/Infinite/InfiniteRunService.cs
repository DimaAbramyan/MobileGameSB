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
    // A future reward/route UI may hold this gate and call RequestContinue when ready.
    // No UI or manual confirmation is required by the default implementation.
    public bool AutoContinueBetweenLevels { get; set; } = true;
    private bool continuationRequested, betweenAnnounced;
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
    { this.config = config; this.generator = generator; this.source = source; }

    public bool TryStartNew(int seed, out string reason) => TryStartNew(seed, config?.difficulty, out reason);

    public bool TryStartNew(int seed, InfiniteDifficultyProfile profile, out string reason)
    {
        reason = null;
        if (config == null || !config.Validate(out reason))
        { reason = config == null ? "Infinite mode is not configured." : reason; return false; }
        if (!config.Offers(profile) || profile.entryMetalCost < 0 || !profile.Snapshot().IsValid)
        { reason = "Selected Infinite difficulty is unavailable or invalid."; return false; }
        var state = new InfiniteRunState { runSeed = seed, generatorVersion = generator.Version,
            difficulty = profile.Snapshot(), phase = InfiniteRunPhase.GeneratingLevel };
        try { state.level = generator.Generate(seed, 1, state.difficulty, config.catalog); }
        catch (Exception error) when (error is ArgumentException || error is InvalidOperationException)
        { reason = error.Message; return false; }
        state.level.baseGoldReward = config.goldRewardPerLevel;
        state.phase = InfiniteRunPhase.Playing;
        Current = state;
        continuationRequested = betweenAnnounced = false;
        LevelLoader.SelectInfinite(config.environment, state.currentLevelIndex);
        StateChanged?.Invoke();
        reason = null;
        return true;
    }

    public bool ValidateSaved(InfiniteRunState state, out string reason)
    {
        reason = "Saved Infinite run is incompatible or incomplete.";
        if (config == null || config.catalog == null || config.environment == null || state == null || state.version != 1 || state.generatorVersion != generator.Version
            || state.currentLevelIndex < 1 || state.difficulty == null || !state.difficulty.IsValid
            || state.level == null || state.level.levelIndex != state.currentLevelIndex
            || state.level.generatorVersion != state.generatorVersion || !double.IsFinite(state.level.threatBudget)
            || state.level.baseGoldReward < 0 || state.levelMetalCollected < 0
            || !Enum.IsDefined(typeof(InfiniteRunPhase), state.phase)
            || config.runBuffCatalog == null || !config.runBuffCatalog.Validate(out _)
            || !config.runBuffCatalog.ValidateState(state.runBuffs)) return false;
        if (state.level.anomalyPlan?.HasAnomalies == true && !state.level.anomalyPlan.IsValid()) return false;
        bool boundary = state.phase == InfiniteRunPhase.LevelCompleted || state.phase == InfiniteRunPhase.BetweenLevels;
        if (state.phase != InfiniteRunPhase.Playing && !boundary) return false;
        if (state.HasLevelReward && (state.phase != InfiniteRunPhase.BetweenLevels
            || !state.levelReward.IsValid(config.runBuffCatalog, state.runBuffs)))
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
        Current = state.Copy();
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

    public void EnterBetweenLevels()
    {
        if (Current == null || betweenAnnounced || Current.phase != InfiniteRunPhase.LevelCompleted
            && Current.phase != InfiniteRunPhase.BetweenLevels) return;
        Current.phase = InfiniteRunPhase.BetweenLevels;
        betweenAnnounced = true;
        BetweenLevelsEntered?.Invoke();
    }

    public bool TryPrepareNextLevel(out string reason)
    {
        reason = "Infinite is not at a completed level boundary.";
        if (!CanContinue) return false;
        if (ContractExpired) { reason = "Devil's Contract has expired."; return false; }
        long next = checked(Current.currentLevelIndex + 1);
        InfiniteLevelPlan plan;
        try { plan = generator.Generate(Current.runSeed, next, Current.difficulty, config.catalog); }
        catch (Exception error) when (error is ArgumentException || error is InvalidOperationException)
        { reason = error.Message; return false; }
        Current.phase = InfiniteRunPhase.GeneratingLevel;
        plan.baseGoldReward = config.goldRewardPerLevel;
        Current.level = plan;
        Current.levelMetalCollected = 0;
        Current.levelReward = null;
        Current.currentLevelIndex = next;
        Current.currentWaveIndex = 0;
        if (Current.runBuffs != null) Current.runBuffs.glassCannonDamagedSlots = 0;
        Current.phase = InfiniteRunPhase.Playing;
        continuationRequested = betweenAnnounced = false;
        LevelLoader.SelectInfinite(config.environment, next);
        BattleStarted?.Invoke();
        reason = null;
        return true;
    }

    public bool TryGetWaves(out List<UnityEngine.GameObject> waves, out string reason)
        => source.TryResolve(Current?.level, out waves, out reason);

    public void ConfigureWave(GameObject instance, int index) => source.ConfigureInstance(instance, Current.level, index);

    public void Finish(bool abandoned)
    {
        if (Current != null && Current.phase != InfiniteRunPhase.RunAbandoned && Current.phase != InfiniteRunPhase.RunDefeated)
        {
            Current.phase = abandoned ? InfiniteRunPhase.RunAbandoned : InfiniteRunPhase.RunDefeated;
            Current.runBuffs = new RunBuffState();
            StateChanged?.Invoke();
        }
    }
}

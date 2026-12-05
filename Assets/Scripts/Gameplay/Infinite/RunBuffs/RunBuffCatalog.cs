using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class RunBuffCatalog
{
    [SerializeReference] private List<RunBuffDefinition> definitions = new()
    { new AbilityCooldownRunBuff(), new FireRateRunBuff(), new SecondChanceRunBuff(), new ShieldUpgradeRunBuff(),
        new KineticDamageRunBuff(), new PlasmaDamageRunBuff(), new HullRegenerationRunBuff(), new ShieldRegenerationRunBuff(),
        new MetalBonusRunBuff(), new PickupRadiusRunBuff(), new HullUpgradeRunBuff(),
        new DevilsContractRunBuff(), new EvasiveReflexRunBuff(), new BallisticAcceleratorRunBuff(), new IncreasedCaliberRunBuff(),
        new ExtraChargeRunBuff(), new AbilityDamageRunBuff(), new OverclockRunBuff(), new ShieldDischargeRunBuff(), new GlassCannonRunBuff(),
        new OverdriveRunBuff(), new EnergyExchangeRunBuff(), new AdventurerRunBuff(), new PowerSurgeRunBuff(),
        new EvolutionRunBuff(), new SelfAssemblyRunBuff(), new ConcentrationRunBuff(), new EnduranceRunBuff(),
        new PrecisionRunBuff(), new ResonanceRunBuff(), new DeathDanceRunBuff(), new ReversalRunBuff(), new LensDistortionRunBuff(),
        new EmergencyShieldRunBuff(), new DangerCloseRunBuff(), new RetaliationRunBuff(), new TransmutationRunBuff(),
        new AbsoluteContourRunBuff(), new AnnihilationRunBuff(), new EnergyOverloadRunBuff(), new CrystallizationRunBuff() };
    [SerializeField, HideInInspector] private int contentVersion;
    // Explicit one-time migration for configs that already serialized the original four definitions.
    public void UpgradeContent()
    {
        if (contentVersion >= 15 || definitions == null) return;
        if (contentVersion < 1)
            AddMissing(new KineticDamageRunBuff(), new PlasmaDamageRunBuff(), new HullRegenerationRunBuff(),
                new ShieldRegenerationRunBuff(), new MetalBonusRunBuff(), new PickupRadiusRunBuff(), new HullUpgradeRunBuff());
        if (contentVersion < 2) AddMissing(new DevilsContractRunBuff(), new EvasiveReflexRunBuff());
        if (contentVersion < 3) AddMissing(new BallisticAcceleratorRunBuff(), new IncreasedCaliberRunBuff());
        if (contentVersion < 4) AddMissing(new ExtraChargeRunBuff(), new AbilityDamageRunBuff());
        if (contentVersion < 5) AddMissing(new OverclockRunBuff());
        if (contentVersion < 6) AddMissing(new ShieldDischargeRunBuff(), new GlassCannonRunBuff());
        if (contentVersion < 7) AddMissing(new OverdriveRunBuff(), new EnergyExchangeRunBuff());
        if (contentVersion < 8) AddMissing(new AdventurerRunBuff());
        if (contentVersion < 9) AddMissing(new PowerSurgeRunBuff());
        if (contentVersion < 10) AddMissing(new EvolutionRunBuff());
        if (contentVersion < 11) AddMissing(new SelfAssemblyRunBuff());
        if (contentVersion < 12) AddMissing(new ConcentrationRunBuff(), new EnduranceRunBuff(), new PrecisionRunBuff(), new ResonanceRunBuff(), new DeathDanceRunBuff());
        if (contentVersion < 13) AddMissing(new ReversalRunBuff(), new LensDistortionRunBuff());
        if (contentVersion < 14) AddMissing(new EmergencyShieldRunBuff(), new DangerCloseRunBuff(), new RetaliationRunBuff(), new TransmutationRunBuff());
        AddMissing(new AbsoluteContourRunBuff(), new AnnihilationRunBuff(), new EnergyOverloadRunBuff(), new CrystallizationRunBuff());
        contentVersion = 15;
    }

    private void AddMissing(params RunBuffDefinition[] additions)
    {
        foreach (var added in additions)
            if (!definitions.Exists(entry => entry != null && entry.Id == added.Id)) definitions.Add(added);
    }
    public IReadOnlyList<RunBuffDefinition> Definitions { get { UpgradeContent(); return definitions.AsReadOnly(); } }
    public bool TryGet(string id, out RunBuffDefinition definition)
    {
        definition = null;
        UpgradeContent();
        if (definitions == null) return false;
        foreach (var entry in definitions) if (entry != null && entry.Id == id) { definition = entry; return true; }
        return false;
    }
    public decimal GetAdventurerBonusFraction(RunBuffState state, BattleAnomalyPlan anomalies)
    {
        if (state?.buffs == null || !state.buffs.Exists(progress => progress.id == AdventurerRunBuff.Key && progress.level == 1)
            || !TryGet(AdventurerRunBuff.Key, out var definition) || definition is not AdventurerRunBuff adventurer)
            return 0m;
        return adventurer.GetBonusFraction(anomalies);
    }

    public bool Validate(out string reason)
    {
        reason = "Run Buff catalog has invalid or duplicate definitions.";
        UpgradeContent();
        if (definitions == null) return false;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var definition in definitions)
            if (definition == null || !definition.IsConfigured || !ids.Add(definition.Id)) return false;
        reason = null; return true;
    }
    public bool ValidateState(RunBuffState state)
    {
        UpgradeContent();
        // Old Infinite checkpoints have no buff payload and mean an empty list.
        if (state == null) return true;
        if (state.version is not (1 or 2) || state.randomDraws < 0 || state.evasionDraws < 0 || (state.glassCannonDamagedSlots & ~3) != 0 || state.buffs == null || state.buffs.Count > definitions.Count
            || !state.TryGetMetalRemainder(out _) || (state.emergencyShieldUsed & ~3) != 0
            || state.grazingBarrierFirst is < 0 or >= DangerCloseRunBuff.FirstThreshold
            || state.grazingBarrierSecond is < 0 or >= DangerCloseRunBuff.FirstThreshold) return false;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var modifiers = RunBuffModifiers.Identity;
        long charges = 0;
        foreach (var progress in state.buffs)
        {
            if (progress == null || progress.level <= 0 || !ids.Add(progress.id)
                // Reward caps can change. Previously earned levels remain valid within the mechanic's own limit.
                || !TryGet(progress.id, out var definition) || progress.level > definition.HardLevelLimit || progress.shieldBySlot == null || progress.shieldBySlot.Length != 2
                || !float.IsFinite(progress.shieldBySlot[0]) || !float.IsFinite(progress.shieldBySlot[1])
                || progress.hullBySlot != null && progress.hullBySlot.Length != 0 && (progress.hullBySlot.Length != 2
                    || !float.IsFinite(progress.hullBySlot[0]) || !float.IsFinite(progress.hullBySlot[1])
                    || progress.hullBySlot[0] < 0f || progress.hullBySlot[1] < 0f)
                || progress.shieldBySlot[0] < 0 || progress.shieldBySlot[1] < 0 || !definition.Validate(progress)) return false;
            if (definition is not DevilsContractRunBuff && progress.contractDeadline != 0) return false;
            if (definition is not EvolutionRunBuff && progress.evolutionFromLevel != 0) return false;
            try { definition.Accumulate(progress, ref modifiers); }
            catch (OverflowException) { return false; }
            charges += progress.remainingRevives;
        }
        return modifiers.IsValid && charges <= int.MaxValue
            && (state.glassCannonDamagedSlots == 0 || modifiers.HasGlassCannon)
            && (state.emergencyShieldUsed == 0 || modifiers.EmergencyBarrier > 0)
            && (modifiers.GrazingBarrierThreshold > 0 || state.grazingBarrierFirst == 0 && state.grazingBarrierSecond == 0)
            && state.crystallizedFirst >= 0f && state.crystallizedFirst <= modifiers.CrystallizationLimit
            && state.crystallizedSecond >= 0f && state.crystallizedSecond <= modifiers.CrystallizationLimit;
    }

    internal bool TryAdvance(RunBuffDefinition definition, RunBuffState state, int seed, bool hasTeam,
        long completedLevels, long currentLevel, out RunBuffState updated, out string reason, int selectedSlot = -1)
    {
        updated = null;
        reason = "Run Buff level limit reached.";
        if ((state?.GetLevel(definition.Id) ?? 0) >= definition.MaximumLevel) return false;
        var draft = state?.Copy() ?? new RunBuffState();
        if (draft.randomDraws == long.MaxValue) return false;
        var progress = draft.buffs.Find(entry => entry.id == definition.Id);
        if (progress == null)
        {
            progress = new RunBuffProgress { id = definition.Id };
            draft.buffs.Add(progress);
        }
        progress.level++;
        if (!definition.TryGrant(new RunBuffGrantContext(draft, seed, hasTeam, completedLevels, currentLevel, selectedSlot), progress, out reason))
            return false;
        reason = "Run Buff effect exceeds valid numeric limits.";
        if (!ValidateState(draft)) return false;
        updated = draft;
        reason = null;
        return true;
    }

    internal RunBuffModifiers GetModifiers(RunBuffState state)
    {
        var modifiers = RunBuffModifiers.Identity;
        if (state?.buffs != null)
            foreach (var progress in state.buffs)
                if (TryGet(progress.id, out var definition)) definition.Accumulate(progress, ref modifiers);
        return modifiers;
    }

    internal bool TryRemoveRank(RunBuffDefinition definition, RunBuffState state, out RunBuffState updated)
    {
        updated = null;
        if (!definition.SupportsReforgeRemoval || (state?.GetLevel(definition.Id) ?? 0) == 0) return false;
        var draft = state.Copy();
        var progress = draft.buffs.Find(item => item.id == definition.Id);
        if (--progress.level == 0) draft.buffs.Remove(progress);
        if (!ValidateState(draft)) return false;
        updated = draft;
        return true;
    }

    internal static RunBuffDefinition DrawUniform(List<RunBuffDefinition> sortedCandidates, ref InfiniteRandomStream random)
    {
        if (sortedCandidates.Count == 0) return null;
        return sortedCandidates[(int)(random.Next() % (uint)sortedCandidates.Count)];
    }

    internal List<RunBuffDefinition> BuildSelectionPool(ContentRarity rarity, Func<RunBuffDefinition, bool> eligible)
    {
        var candidates = new List<RunBuffDefinition>();
        foreach (var definition in Definitions)
            if (definition.Rarity == rarity && eligible(definition)) candidates.Add(definition);
        candidates.Sort((left, right) => StringComparer.Ordinal.Compare(left.Id, right.Id));
        return candidates;
    }

    internal float AbilityCooldownFactor(RunBuffState state, bool legacy = false)
    {
        int level = state?.GetLevel(AbilityCooldownRunBuff.Key) ?? 0;
        if (level == 0 || !TryGet(AbilityCooldownRunBuff.Key, out var definition) || definition is not AbilityCooldownRunBuff cooldown)
            return 1f;
        if (legacy) return cooldown.LegacyCooldownFactor(level);
        var modifiers = RunBuffModifiers.Identity;
        cooldown.Accumulate(new RunBuffProgress { level = level }, ref modifiers);
        return modifiers.AbilityCooldown;
    }
}

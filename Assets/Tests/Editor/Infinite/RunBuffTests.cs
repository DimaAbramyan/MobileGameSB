using System;
using System.Reflection;
using NUnit.Framework;

public sealed class RunBuffTests
{
    static void Run(string method)
    {
        try { Type.GetType("InfiniteModeRegression, Assembly-CSharp-Editor", true).GetMethod(method).Invoke(null, null); }
        catch (TargetInvocationException error) { throw error.InnerException; }
    }
    [Test] public void CombatConversionReversalBatch() => Run("CombatConversionReversalBatch");
    [Test] public void CombatConversionReversalPurge() => Run("CombatConversionReversalPurge");
    [Test] public void TransmutationUsesOnlyPlayerDestructionEvents() => Run("TransmutationDestructionEvents");
    [Test] public void TransmutationUsesOrdinaryMetalPickups() => Run("TransmutationUsesOrdinaryMetalPickups");
    [Test] public void BarrierBuffsCombatAndCheckpoint() => Run("BarrierBuffsCombatAndCheckpoint");
    [Test] public void BarrierBuffsSingleShipMutation() => Run("BarrierBuffsSingleShipMutation");
    [Test] public void AnnihilationEcsPolicyAndConversions() => Run("AnnihilationEcsPolicyAndConversions");
    [Test] public void RareDefensesForTwoShips() => Run("RareDefensesForTwoShips");
    [Test] public void RareDefensesForOneMutationShip() => Run("RareDefensesForOneMutationShip");
    [Test] public void CombatConversionLensSelectionAndGeometry() => Run("CombatConversionLensSelectionAndGeometry");
    [Test] public void ShipBarriersAbsorbDamageInOrderAndShieldGrantsTemporaryBarrier() => Run("ShipBarrierDamageAndAbility");
    [Test] public void ShipBarriersSurviveCheckpointAndMigrateLegacyData() => Run("ShipBarrierCheckpoint");
    [Test] public void ContractAndReflexSmoke() => Run("ContractAndReflexSmoke");
    [Test] public void GrazingBuffsStackAndRestore() => Run("GrazingBuffsStackAndRestore");
    [Test] public void GrazingBuffsDecayAndDensity() => Run("GrazingBuffsDecayAndDensity");
    [Test] public void GrazingSharedDecay() => Run("GrazingSharedDecay");
    [Test] public void GrazingShipBonusesHudAndCheckpoint() => Run("GrazingShipBonusesHudAndCheckpoint");
    [Test] public void GrazingGameObjectSweep() => Run("GrazingGameObjectSweep");
    [Test] public void GrazingEcsSweepAndDensity() => Run("GrazingEcsSweepAndDensity");
    [Test] public void SelfAssemblyBattleLifecycle() => Run("SelfAssemblyBattleLifecycle");
    [Test] public void SelfAssemblyRewardCap() => Run("SelfAssemblyRewardCap");
    [Test] public void RebalancedRunBuffsAndLimits() => Run("RebalancedRunBuffsAndLimits");
    [Test] public void RebalancedRecoveryMigratesLegacyCheckpoint() => Run("RebalancedRecoveryMigratesLegacyCheckpoint");
    [Test] public void EvolutionVictoryCheckpointAndDefeat() => Run("EvolutionVictoryCheckpointAndDefeat");
    [Test] public void PowerSurgeRareRewardAndLimit() => Run("PowerSurgeRareRewardAndLimit");
    [Test] public void BallisticsBuffsLifecycle() => Run("BallisticsBuffsLifecycle");
    [Test] public void BallisticsBuffsEntityWeapons() => Run("BallisticsBuffsEntityWeapons");
    [Test] public void BallisticsBuffsContinuousBeams() => Run("BallisticsBuffsContinuousBeams");
    [Test] public void AbilityBuffsChargesDamageAndRestore() => Run("AbilityBuffsChargesDamageAndRestore");
    [Test] public void AbilityBuffsMapFiltering() => Run("AbilityBuffsMapFiltering");
    [Test] public void OverclockOrderingAndCheckpoint() => Run("OverclockOrderingAndCheckpoint");
    [Test] public void DamageResponseLevelsAndRewards() => Run("DamageResponseLevelsAndRewards");
    [Test] public void GlassCannonCheckpointAndFightBoundaries() => Run("GlassCannonCheckpointAndFightBoundaries");
    [Test] public void AbilityRecoveryBuffsOrdinaryAndCharges() => Run("AbilityRecoveryBuffsOrdinaryAndCharges");
    [Test] public void AbilityRecoveryBuffsOverclockAndRestore() => Run("AbilityRecoveryBuffsOverclockAndRestore");
    [Test] public void AdventurerVictoryAndDefeat() => Run("AdventurerVictoryAndDefeat");
    [Test] public void AdventurerCheckpointRetryAndMetalBonus() => Run("AdventurerCheckpointRetryAndMetalBonus");
    [Test] public void Preflight() => Run("RunBuffPreflight");
    [Test] public void CatalogStackingAndClassicIsolation() => Run("RunBuffCatalogStacksAndIsolation");
    [Test] public void AbilitiesWeaponsSwitchingAndExistingModifiers() => Run("RunBuffRecoveryAndWeaponModifiers");
    [Test] public void ShieldTargetsUseRunSeedAndRebindingIsIdempotent() => Run("RunBuffShieldDeterminism");
    [Test] public void PersistenceRepeatedRestoreAndStageBoundaries() => Run("RunBuffCheckpointsAndBoundaries");
    [Test] public void InvalidPayloadLegacyRunsAndLifecycleReset() => Run("RunBuffValidationAndReset");
    [Test] public void SevenNewBuffsApplyIndividuallyStackAndRespectHullRegenCap() => Run("AdditionalBuffIndividualStacks");
    [Test] public void TypedDamageUsesExistingShieldProfilesAndHullPassives() => Run("AdditionalBuffTypedDamage");
    [Test] public void RealMetalPickupsPreserveFractionsRewardsAndCheckpointRollback() => Run("AdditionalBuffMetalFractionsAndCheckpoint");
    [Test] public void HullAllocationsAllElevenBuffsLegacySavesAndCatalogMigration() => Run("AdditionalBuffHullAllocationAndLegacy");
}

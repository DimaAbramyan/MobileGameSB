using System;
using System.Reflection;
using NUnit.Framework;

public sealed class InfiniteModeTests
{
    [Test] public void PortalInfluenceAndNavigation() => Run("PortalInfluenceAndNavigation");
    [Test] public void PortalCheckpoint() => Run("PortalCheckpoint");
    [Test] public void MerchantCheckpoint() => Run("MerchantCheckpoint");
    [Test] public void MerchantTransactions() => Run("MerchantTransactions");
    [Test] public void ShipSelectionWindowAndRecovery() => Run("ShipSelectionWindowAndRecovery");
    [Test] public void NodeDistributionConstraints() => Run("NodeDistributionConstraints");
    static void Run(string name)
    {
        try { Type.GetType("InfiniteModeRegression, Assembly-CSharp-Editor", true).GetMethod(name).Invoke(null, null); }
        catch (TargetInvocationException error) { throw error.InnerException; }
    }
    [Test] public void SameInputsAreDeterministic() => Run("Determinism");
    [Test] public void LayeredMapConnectivity() => Run("LayeredMapConnectivity");
    [Test] public void SectorWaveCountProgression() => Run("SectorWaveCountProgression");
    [Test] public void EventOccurrenceLimits() => Run("EventOccurrenceLimits");
    [Test] public void SectorGenerationModifiers() => Run("SectorGenerationModifiers");
    [Test] public void HardBattleBudgets() => Run("HardBattleBudgets");
    [Test] public void ProceduralBattleCheckpointAndRollback() => Run("ProceduralBattleCheckpointAndRollback");
    [Test] public void LayeredMapConfigurations() => Run("LayeredMapConfigurations");
    [Test] public void LayeredMapContentIsolation() => Run("LayeredMapContentIsolation");
    [Test] public void MixedMapNodesPreserveTopologyAndBattleContent() => Run("LayeredMapMixedNodeTypes");
    [Test] public void SectorRouteAndLegacyCheckpointRoundTrip() => Run("SectorRouteCheckpointAndLegacy");
    [Test] public void EventRewardsAreAtomicAndDeterministic() => Run("EventRewardsAreAtomicAndDeterministic");
    [Test] public void BatteryChoicesAndBattleEffects() => Run("BatteryChoicesAndBattleEffects");
    [Test] public void BatteryPrefabAndLocalizations() => Run("BatteryPrefabAndLocalizations");
    [Test] public void OpeningRoutePrecedesFirstBattle() => Run("OpeningRoutePrecedesFirstBattle");
    [Test] public void RoutePrototypeVisualsAndPreviewIsolation() => Run("RoutePrototypeVisualsAndPreviewIsolation");
    [Test] public void EventAssetsAndLocalesAreWired() => Run("EventAssetsAndLocalesAreWired");
    [Test] public void SeedsVaryOrderAndCountsStayFourToSeven() => Run("SeedsAndRange");
    [Test] public void LevelsAreIndependentAndGlobalRandomIsUntouched() => Run("IndependentLevelsAndRandom");
    [Test] public void GenerationNeverMutatesSourceAssets() => Run("ImmutableSources");
    [Test] public void EmptySingleAndInvalidCatalogsAreBounded() => Run("SmallAndInvalidCatalogs");
    [Test] public void WeightsThreatAndAllowedMechanicsAffectSelection() => Run("WeightsAndConstraints");
    [Test] public void CompletionAndLevelBoundariesAreIdempotent() => Run("PhasesAndDuplicateCompletion");
    [Test] public void SavedOrderSurvivesCatalogEditsAndRejectsRevisedContent() => Run("SavedPlanSurvivesCatalogChanges");
    [Test] public void PersistencePreservesShipsAndDoesNotAwardClassicProgress() => Run("PersistenceAndLootIsolation");
    [Test] public void RecoveryDoesNotReplayCompletedLevel() => Run("RecoveryAtCompletedLevelBoundary");
    [Test] public void OldClassicDataAndUnknownInfiniteContentAreSafe() => Run("LegacyAndUnknownContent");
}

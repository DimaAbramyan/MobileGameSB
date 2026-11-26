using System;
using System.Reflection;
using NUnit.Framework;

public sealed class InfiniteModeTests
{
    static void Run(string name)
    {
        try { Type.GetType("InfiniteModeRegression, Assembly-CSharp-Editor", true).GetMethod(name).Invoke(null, null); }
        catch (TargetInvocationException error) { throw error.InnerException; }
    }
    [Test] public void SameInputsAreDeterministic() => Run("Determinism");
    [Test] public void LayeredMapConnectivity() => Run("LayeredMapConnectivity");
    [Test] public void LayeredMapConfigurations() => Run("LayeredMapConfigurations");
    [Test] public void LayeredMapContentIsolation() => Run("LayeredMapContentIsolation");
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

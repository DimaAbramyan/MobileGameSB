using System;
using System.Reflection;
using NUnit.Framework;
public sealed class SubwaveCatalogTests
{
    static void Run(string name) { try { Type.GetType("SubwaveCatalogRegression, Assembly-CSharp-Editor",true).GetMethod(name).Invoke(null,null); } catch(TargetInvocationException e) { throw e.InnerException; } }
    [Test] public void Identity() => Run("Identity");
    [Test] public void ContentRepetition() => Run("ContentRepetition");
    [Test] public void MaskValidation() => Run("MaskValidation");
    [Test] public void ConnectedShapes() => Run("ConnectedShapes");
    [Test] public void Compatibility() => Run("Compatibility");
    [Test] public void StaticSafety() => Run("StaticSafety");
    [Test] public void ManualAuto() => Run("ManualAuto");
    [Test] public void FixedSource() => Run("FixedSource");
    [Test] public void DisabledAndFilters() => Run("DisabledAndFilters");
    [Test] public void LocalSizeFilter() => Run("LocalSizeFilter");
    [Test] public void BudgetReservesRequiredGroupsAndCopies() => Run("BudgetReservesRequiredGroupsAndCopies");
    [Test] public void BudgetWeightsAndManualSlots() => Run("BudgetWeightsAndManualSlots");
    [Test] public void BudgetCountsRotatedFreeCopies() => Run("BudgetCountsRotatedFreeCopies");
    [Test] public void BudgetUtilizationRetriesAndKeepsBestPreview() => Run("BudgetUtilizationRetriesAndKeepsBestPreview");
    [Test] public void BlueprintCatalogWeightsAndFallback() => Run("BlueprintCatalogWeightsAndFallback");
    [Test] public void DifficultyCurveBudgets() => Run("DifficultyCurveBudgets");
    [Test] public void RolesFilterAutomaticAndFree() => Run("RolesFilterAutomaticAndFree");
    [Test] public void RolesFilterManualAndFixedSource() => Run("RolesFilterManualAndFixedSource");
    [Test] public void AutomaticRealPacking() => Run("AutomaticRealPacking");
    [Test] public void AlternativeSearch() => Run("AlternativeSearch");
    [Test] public void LimitsAndAttempts() => Run("LimitsAndAttempts");
    [Test] public void GlobalInstanceCap() => Run("GlobalInstanceCap");
    [Test] public void LinkedThenFree() => Run("LinkedThenFree");
    [Test] public void FreeOverrides() => Run("FreeOverrides");
    [Test] public void DeterminismAndCatalogOrder() => Run("DeterminismAndCatalogOrder");
    [Test] public void PlanMetadata() => Run("PlanMetadata");
    [Test] public void AnchorCoordinates() => Run("AnchorCoordinates");
    [Test] public void TimeInheritance() => Run("TimeInheritance");
    [Test] public void CopiedCatalogPlacementMatchesPreviewAndRuntime() => Run("CopiedCatalogPlacementMatchesPreviewAndRuntime");
    [Test] public void PersistenceAndUndo() => Run("PersistenceAndUndo");
    [Test] public void Preview() => Run("Preview");
}

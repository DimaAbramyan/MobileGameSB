using System;
using System.Reflection;
using NUnit.Framework;
public sealed class WaveBlueprintTests
{
    static void Run(string name) { try { Type.GetType("WaveBlueprintRegression, Assembly-CSharp-Editor", true).GetMethod(name).Invoke(null, null); } catch (TargetInvocationException e) { throw e.InnerException; } }
    [Test] public void EmptyMatrixAndCellTypesRoundtrip() => Run("MatrixAndCellSerialization");
    [Test] public void HalfCellOffsetsSupportMixedFormationsAndCopies() => Run("HalfCellOffsets");
    [Test] public void GroupsAndFreeRegionsUseFourConnectivity() => Run("FourConnectedGroupsAndFreeRegions");
    [Test] public void ManualMasksRespectParentsOverlapAndReserve() => Run("ManualContainmentOverlapAndReserve");
    [Test] public void AutoPackingIsDeterministicBoundedAndIndependent() => Run("AutomaticPackingAndSeed");
    [Test] public void ReferenceCoordinatesIgnoreExpandedCameraViewport() => Run("BoundsAndCoordinates");
    [Test] public void LinkedCopiesReuseResultsInGridSpace() => Run("LinkedCopiesReuseResultsInGridSpace");
    [Test] public void LinkedCopySourcesMatchAcrossOrientations() => Run("LinkedCopySourcesMatchAcrossOrientations");
    [Test] public void FreeCopiesReuseWholeFootprintsAndEmptyCells() => Run("FreeCopiesReuseWholeFootprintsAndEmptyCells");
    [Test] public void SpawnTimesAreExactInheritedRandomizedAndValidated() => Run("SpawnIntervalsAndInheritance");
    [Test] public void FreeOverridesRejectChangedGeometry() => Run("FreeOverridesDoNotMigrateToOtherGeometry");
    [Test] public void ImpossibleMasksReportErrorsOrExplicitPartialResults() => Run("AttemptsAndPartialResultsAreBounded");
    [Test] public void AssetsSaveLoadDuplicateUndoAndRedo() => Run("AssetSaveLoadAndUndo");
    [Test] public void DelayedPreviewPreservesSeekSnapshotsPauseStopAndReplay() => Run("DelayedPreviewTransport");
    [Test] public void UnassignedAndIncompatibleContentAreNotExecutable() => Run("UnassignedAndOversizedContentCannotRun");
}

using System;
using System.Reflection;
using NUnit.Framework;

public sealed class FlanksCompositionTests
{
    static void Run(string name)
    {
        try { Type.GetType("FlanksRegression, Assembly-CSharp-Editor", true).GetMethod(name).Invoke(null, null); }
        catch (TargetInvocationException error) { throw error.InnerException; }
    }
    [Test] public void StableSlotsAndSeedsPreserveGlobalRandom() => Run("LayoutContract");
    [Test] public void UnsafeWorldRoutesAndExternalReferencesAreRejected() => Run("RejectUnsafeCoordinatesAndReferences");
    [Test] public void RealSourcesShootAndPreviewSupportsSeekSnapshotsStopRestart() => Run("PreviewTransportAndImmutableSources");
    [Test] public void OrdinaryWavePreviewKeepsItsTransport() => Run("OrdinaryPreviewStillWorks");
    [Test] public void GlobalOriginsKeepTheirMeaningAndSlotsFollowGameplayBounds() => Run("OriginPoliciesAndBounds");
    [Test] public void ChildLaserAndBurstObjectsAreCleanedOnlyForTheirOwner() => Run("ScopedChildrenLasersAndBurstCleanup");
}

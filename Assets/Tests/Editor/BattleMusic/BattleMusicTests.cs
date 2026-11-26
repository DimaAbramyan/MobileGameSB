using System;
using System.Reflection;
using NUnit.Framework;

public sealed class BattleMusicTests
{
    private static void Run(string name)
    {
        try { Type.GetType("BattleMusicRegression, Assembly-CSharp-Editor", true).GetMethod(name).Invoke(null, null); }
        catch (TargetInvocationException error) { throw error.InnerException; }
    }
    [SetUp] public void GuardUnsavedWork() => Run("Preflight");
    [Test] public void SevenOriginalTracksAreStreamingAndKeepCreditsAndHashes() => Run("CatalogAndProvenance");
    [Test] public void SelectionPersistsWithoutChangingUserVolumeOrStartingMenuMusic() => Run("SaveSelectionAndVolumeIsolation");
    [Test] public void MissingAndDamagedClipsCannotReplaceTheSelection() => Run("MissingAndDamagedClips");
    [Test] public void LabelsUseUnityLocalizationAndPreserveOtherProviders() => Run("LocalizationUsesExistingDatabase");
}

#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine.TestTools;

public sealed class BattleMusicPlayModeTests
{
    private static IEnumerator Run(string name)
    {
        try { return (IEnumerator)Type.GetType("BattleMusicRegression, Assembly-CSharp-Editor", true).GetMethod(name).Invoke(null, null); }
        catch (TargetInvocationException error) { throw error.InnerException; }
    }
    [UnityTest] public IEnumerator PauseCrossfadeVolumeChangesResumeAndLoop() => Run("PlayCrossfadePauseVolumeAndLoop");
    [UnityTest] public IEnumerator RapidChoicesSceneChangesAndMenuReturnKeepOneOwner() => Run("PlayRapidSwitchesAndSceneOwnership");
    [UnityTest] public IEnumerator ExistingAudioSectionSelectsTracksAndShowsAllCredits() => Run("PlayExistingAudioPanelAndCredits");
    [UnityTest] public IEnumerator LegacySettingsUsesSharedBgmAndCatalog() => Run("PlayLegacySettingsAdapter");
    [UnityTest] public IEnumerator AllSevenOriginalFilesPlayThroughExistingFmod() => Run("PlayAllOriginalStreams");
    [Test] public void DamagedStreamKeepsPreviousMusicAndSave()
    {
        // FMOD reports the deliberately invalid decoder input through its error callback as well as RESULT.
        bool previous = LogAssert.ignoreFailingMessages;
        try
        {
            LogAssert.ignoreFailingMessages = true;
            Type.GetType("BattleMusicRegression, Assembly-CSharp-Editor", true).GetMethod("PlayDamagedStreamRetainsSelection").Invoke(null, null);
        }
        catch (TargetInvocationException error) { throw error.InnerException; }
        finally { LogAssert.ignoreFailingMessages = previous; }
    }
}
#endif

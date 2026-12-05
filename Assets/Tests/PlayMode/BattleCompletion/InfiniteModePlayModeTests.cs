#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine.TestTools;

public sealed class InfiniteModePlayModeTests
{
    static object Run(string method)
    {
        try { return Type.GetType("InfiniteModeRegression, Assembly-CSharp-Editor", true).GetMethod(method).Invoke(null, null); }
        catch (TargetInvocationException error) { throw error.InnerException; }
    }
    [UnityTest] public IEnumerator TwoLevelsPreserveShipsCleanEcsAndUseExistingGameOver()
        => (IEnumerator)Run("PlayTwoLevelsAndDefeat");
    [UnityTest] public IEnumerator VoluntaryExitAndNewRunKeepTheSelectedTeam()
        => (IEnumerator)Run("PlayAbandonAndRestart");
    [UnityTest] public IEnumerator MixedSectorRouteDisplaysEventsAndStartsOnlyBattleNodes()
        => (IEnumerator)Run("PlayMixedSectorRoute");
    [Test] public void ExistingLauncherUsesSelectedShipsWeaponsAndAppearance()
        => Run("LaunchUsesSelectedLoadouts");
    [UnityTest] public IEnumerator ConfiguredButtonStartsActualSceneAndTwoLevelsWithoutUserSaveChanges()
        => (IEnumerator)Run("PlayConfiguredButtonAndActualScene");
}
#endif

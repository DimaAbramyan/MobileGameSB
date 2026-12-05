#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine.TestTools;

public sealed class RunBuffPlayModeTests
{
    [UnityTest]
    public IEnumerator GrazingBuffsPickupContact()
        => (IEnumerator)Type.GetType("InfiniteModeRegression, Assembly-CSharp-Editor", true).GetMethod("GrazingBuffsPickupContact").Invoke(null, null);

    [UnityTest]
    public IEnumerator GrazingDecayUsesBattleTime()
        => (IEnumerator)Type.GetType("InfiniteModeRegression, Assembly-CSharp-Editor", true).GetMethod("GrazingDecayUsesBattleTime").Invoke(null, null);

    [UnityTest]
    public IEnumerator PowerSurgePickupsAndCheckpoint()
        => (IEnumerator)Type.GetType("InfiniteModeRegression, Assembly-CSharp-Editor", true).GetMethod("PowerSurgePickupsAndCheckpoint").Invoke(null, null);

    [UnityTest]
    public IEnumerator AbilityRecoveryBuffsHeldPhase()
        => (IEnumerator)Type.GetType("InfiniteModeRegression, Assembly-CSharp-Editor", true).GetMethod("AbilityRecoveryBuffsHeldPhase").Invoke(null, null);

    [UnityTest]
    public IEnumerator ShieldDischargeHitsAndAnomaly()
        => (IEnumerator)Type.GetType("InfiniteModeRegression, Assembly-CSharp-Editor", true).GetMethod("ShieldDischargeHitsAndAnomaly").Invoke(null, null);

    [UnityTest]
    public IEnumerator OverclockPhantomPhase()
        => (IEnumerator)Type.GetType("InfiniteModeRegression, Assembly-CSharp-Editor", true).GetMethod("OverclockPhantomPhase").Invoke(null, null);

    [UnityTest]
    public IEnumerator BallisticsBuffsBeamCollision()
        => (IEnumerator)Type.GetType("InfiniteModeRegression, Assembly-CSharp-Editor", true).GetMethod("BallisticsBuffsBeamCollision").Invoke(null, null);

    [UnityTest]
    public IEnumerator RealRegenerationConditionsDelaysCheckpointAndMagnetCollection()
        => (IEnumerator)Type.GetType("InfiniteModeRegression, Assembly-CSharp-Editor", true).GetMethod("PlayAdditionalBuffRegenerationAndMagnet").Invoke(null, null);
    [UnityTest]
    public IEnumerator ActualSceneDifferentHullsMountedWeaponsStagesAndRevival()
        => (IEnumerator)Type.GetType("InfiniteModeRegression, Assembly-CSharp-Editor", true).GetMethod("PlayConfiguredRunBuffsAndActualScene").Invoke(null, null);

    [UnityTest]
    public IEnumerator NestedDeathsReviveExactlyOnce()
        => (IEnumerator)Type.GetType("InfiniteModeRegression, Assembly-CSharp-Editor", true).GetMethod("PlayRunBuffNestedDeaths").Invoke(null, null);

    [UnityTest]
    public IEnumerator TeamDeathRevivalDuplicateCallbacksCheckpointAndFinalGameOver()
    {
        IEnumerator routine;
        try { routine = (IEnumerator)Type.GetType("InfiniteModeRegression, Assembly-CSharp-Editor", true).GetMethod("PlayRunBuffTeamRevival").Invoke(null, null); }
        catch (TargetInvocationException error) { throw error.InnerException; }
        return routine;
    }
}
#endif

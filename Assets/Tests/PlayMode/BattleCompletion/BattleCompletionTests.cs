using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.IO;
using NUnit.Framework;
using Unity.Entities;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class BattleThreatProbe : MonoBehaviour
{
    public int Emissions;
    public void Emit() { Emissions++; }
    public IEnumerator Delayed() { yield return new WaitForSeconds(.05f); Emissions++; }
}

public sealed class BattleCompletionTests
{
    const BindingFlags F = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    readonly List<UnityEngine.Object> objects = new();
    object manager, previousLevel;
    GameObject host, gameOver, victory, activeWave;
    float previousScale;
    string rewardSaveRoot;
    static Type T(string name) => Type.GetType(name + ", Assembly-CSharp", true);
    static object G(object obj, string field) => obj.GetType().GetField(field, F).GetValue(obj);
    static void S(object obj, string field, object value) => obj.GetType().GetField(field, F).SetValue(obj, value);
    static object Invoke(object obj, string name, params object[] args) => obj.GetType().GetMethod(name, F).Invoke(obj, args);
    GameObject Object(string name) { var go = new GameObject(name); objects.Add(go); return go; }

    [SetUp] public void Setup()
    {
        previousScale = Time.timeScale; Time.timeScale = 1;
        previousLevel = T("LevelLoader").GetField("SelectedLevelConfig").GetValue(null);
        var level = ScriptableObject.CreateInstance(T("LevelConfig")); objects.Add(level);
        var placeholder = Object("Unactivated fixture wave"); placeholder.SetActive(false);
        S(level, "waves", new[] { placeholder });
        S(level, "id", (int)T("LevelLoader").GetField("LevelIndex").GetValue(null));
        T("LevelLoader").GetField("SelectedLevelConfig").SetValue(null, level);
        host = Object("WaveManager fixture"); host.SetActive(false);
        manager = host.AddComponent(T("WaveManager")); ((Behaviour)manager).enabled = false;
        rewardSaveRoot = Path.Combine(Path.GetTempPath(), "GameBattleCompletionTests", Guid.NewGuid().ToString("N"));
        var saves = Activator.CreateInstance(T("SaveManager"), rewardSaveRoot);
        S(manager, "resourceWallet", LevelRewardsTests.CreateWallet(saves, objects));
        S(manager, "levelProgressService", Activator.CreateInstance(T("LevelProgressService"), saves));
        gameOver = Object("GameOver fixture"); gameOver.SetActive(false);
        victory = Object("Victory fixture"); victory.SetActive(false);
        S(manager, "GameOver", gameOver); S(manager, "EndGame", victory); S(manager, "enableDebugLogs", false);
        host.SetActive(true); // Awake initializes normal state; disabled component does not auto-start waves.
        activeWave = Object("Active fixture wave");
        S(manager, "currentWaveInstance", activeWave);
    }
    [TearDown] public void Cleanup()
    {
        T("LevelLoader").GetField("SelectedLevelConfig").SetValue(null, previousLevel);
        for (int i = objects.Count - 1; i >= 0; i--) if (objects[i] != null) UnityEngine.Object.DestroyImmediate(objects[i]);
        objects.Clear(); Time.timeScale = previousScale;
        if (rewardSaveRoot != null && Directory.Exists(rewardSaveRoot)
            && Path.GetFullPath(rewardSaveRoot).StartsWith(Path.Combine(Path.GetTempPath(), "GameBattleCompletionTests") + Path.DirectorySeparatorChar))
            Directory.Delete(rewardSaveRoot, true);
    }
    void Defeat() => Invoke(manager, "MainHeroIsDead");
    void AssertStopped()
    {
        Assert.That(gameOver.activeSelf, Is.True);
        Assert.That(victory.activeSelf, Is.False);
        Assert.That(activeWave.activeSelf, Is.False);
        Assert.That(G(manager, "canStartWaves"), Is.False);
        Assert.That(G(manager, "waveRoutine"), Is.Null);
    }
    [UnityTest] public IEnumerator LastShipDeathStopsActiveWaveAndDelayedThreats()
    {
        var probe = activeWave.AddComponent<BattleThreatProbe>(); probe.StartCoroutine(probe.Delayed()); probe.Invoke(nameof(BattleThreatProbe.Emit), .05f);
        Defeat(); AssertStopped();
        yield return new WaitForSeconds(.1f);
        Assert.That(probe.Emissions, Is.Zero);
    }
    [UnityTest] public IEnumerator DeathDuringNextWaveWaitCancelsCoroutineAndStaleContinuation()
    {
        var popup = Object("Wave popup").AddComponent(T("WaveProgressPopup"));
        S(manager, "waveProgressPopup", popup);
        S(manager, "slowMotionRemaining", 10f);
        var routine = (IEnumerator)Invoke(manager, "ActivateWaveRoutine", true);
        Assert.That(routine.MoveNext(), Is.True);
        S(manager, "waveRoutine", ((MonoBehaviour)manager).StartCoroutine(routine));
        Defeat(); AssertStopped();
        Assert.That(((Component)popup).gameObject.activeSelf, Is.False);
        Time.timeScale = 1;
        yield return new WaitForSeconds(.1f);
        Assert.That(routine.MoveNext(), Is.False, "Even an already captured iterator cannot activate a wave");
    }
    [UnityTest] public IEnumerator DefeatWhilePopupIsVisibleHidesItAndCancelsTransition()
    {
        var popup = Object("Visible popup").AddComponent(T("WaveProgressPopup"));
        S(manager, "waveProgressPopup", popup);
        S(manager, "waveRoutine", ((MonoBehaviour)manager).StartCoroutine((IEnumerator)Invoke(manager, "ActivateWaveRoutine", true)));
        Assert.That(((Component)popup).gameObject.activeSelf, Is.True);
        Defeat(); yield return new WaitForSeconds(.1f);
        Assert.That(((Component)popup).gameObject.activeSelf, Is.False); AssertStopped();
    }
    [Test] public void NormalWaveCompletionStillAdvancesAndShowsVictory()
    {
        Invoke(manager, "CompleteCurrentWave");
        Assert.That(G(manager, "currentWaveIndex"), Is.EqualTo(1));
        Assert.That(victory.activeSelf, Is.True); Assert.That(gameOver.activeSelf, Is.False);
        Assert.That(Time.timeScale, Is.EqualTo(1));
    }
    [Test] public void VictoryImmediatelyAfterAudioPauseEndsCombatPlayback()
    {
        var audio = Activator.CreateInstance(T("AudioVolumeService"), Activator.CreateInstance(T("AudioVolumeSettings")));
        S(manager, "audioService", audio);
        try
        {
            Invoke(audio, "SetBattlePaused", true);
            Invoke(manager, "ReturnToMap");
            Assert.That(victory.activeSelf, Is.True);
            Assert.That(G(audio, "battlePaused"), Is.False);
            Assert.That(G(audio, "battleEnded"), Is.True);
            Invoke(audio, "SetBattlePaused", false);
            Assert.That(G(audio, "battleEnded"), Is.True);
        }
        finally { ((IDisposable)audio).Dispose(); }
    }
    [Test] public void DefeatInsideWaveCompletionEventPreventsTransition()
    {
        var onCleared = manager.GetType().GetEvent("OnWaveCleared");
        onCleared.AddEventHandler(manager, (Action)Defeat);
        int index = (int)G(manager, "currentWaveIndex");
        Invoke(manager, "CompleteCurrentWave");
        AssertStopped(); Assert.That(G(manager, "currentWaveIndex"), Is.EqualTo(index));
    }
    [Test] public void DuplicateDeathDoesNotRepeatCompletionOrToggleUI()
    {
        Defeat(); gameOver.SetActive(false);
        Defeat(); Assert.That(gameOver.activeSelf, Is.False, "Repeated death must not reopen UI");
    }
    [Test] public void EveryEntryPointRejectsAdvanceAfterGameOver()
    {
        Defeat(); int index = (int)G(manager, "currentWaveIndex");
        Invoke(manager, "GoToNextWave"); Invoke(manager, "CompleteCurrentWave");
        Invoke(manager, "Activate"); Invoke(manager, "WhenInlineSubWaveCleared"); Invoke(manager, "ReturnToMap");
        Assert.That(((IEnumerator)Invoke(manager, "ActivateWaveRoutine", false)).MoveNext(), Is.False);
        Assert.That(G(manager, "currentWaveIndex"), Is.EqualTo(index)); AssertStopped();
    }
    [Test] public void VictoryAndManualPauseAreNotReplacedByDefeat()
    {
        Invoke(manager, "ReturnToMap"); Defeat();
        Assert.That(victory.activeSelf, Is.True); Assert.That(gameOver.activeSelf, Is.False);
        Assert.That(Time.timeScale, Is.EqualTo(1));
    }
    [Test] public void DefeatDoesNotResumeManualPauseOrLeaveSlowMotionRunning()
    {
        Time.timeScale = 0;
        S(manager, "slowMotionRemaining", 1f); S(manager, "appliedSlowTimeScale", .3f);
        Defeat(); Assert.That(Time.timeScale, Is.Zero);
        Assert.That(G(manager, "slowMotionRemaining"), Is.EqualTo(0f));
    }
    [TestCase(false)] [TestCase(true)] public void ExistingEcsLasersAreRemovedAndLateSpawnsRejected(bool victory)
    {
        using var world = new World("Battle completion laser check");
        var registryObject = Object("Inactive fixture registry"); registryObject.SetActive(false);
        var registry = registryObject.AddComponent(T("EnemyProjectileCollisionRegistry"));
        var spawner = T("EnemyProjectileEcsSpawner").GetMethod("CreatePerformanceWorld", F).Invoke(null, new object[] { world, registry });
        try
        {
            S(manager, "projectileSpawner", spawner); S(manager, "projectileCollisionRegistry", registry);
            var shooting = Activator.CreateInstance(T("EnemyShootingSettings"));
            Invoke(shooting, "SetProjectileType", Enum.Parse(T("EnemyProjectileType"), "Laser"));
            var requests = Activator.CreateInstance(typeof(List<>).MakeGenericType(T("EnemyProjectileSpawnRequest")));
            var build = T("EnemyAttackProjectileBuilder").GetMethod("AppendEmitter", F);
            var parameters = build.GetParameters(); var args = new object[parameters.Length];
            for (int i = 0; i < args.Length; i++) args[i] = parameters[i].HasDefaultValue && parameters[i].DefaultValue != null && !(parameters[i].DefaultValue is DBNull) && !(parameters[i].DefaultValue is Missing)
                ? parameters[i].DefaultValue : parameters[i].ParameterType.IsValueType ? Activator.CreateInstance(parameters[i].ParameterType) : null;
            args[0] = requests; args[2] = shooting; args[3] = Vector3.zero; args[4] = Vector3.zero; args[5] = Vector3.up;
            args[6] = 1f; args[7] = 1f; args[8] = 0f;
            build.Invoke(null, args);
            Assert.That(Invoke(spawner, "TrySpawnBatch", requests), Is.True);
            Assert.That(spawner.GetType().GetProperty("ActiveLasers").GetValue(spawner), Is.EqualTo(1));
            if (victory) Invoke(manager, "ReturnToMap"); else Defeat();
            Assert.That(world.EntityManager.UniversalQuery.CalculateEntityCount(), Is.Zero);
            Assert.That(spawner.GetType().GetProperty("ActiveLasers").GetValue(spawner), Is.EqualTo(0));
            Assert.That(Invoke(spawner, "TrySpawnBatch", requests), Is.False);
            Assert.That(((Behaviour)registry).enabled, Is.False);
        }
        finally { Invoke(spawner, "Dispose"); }
    }
}

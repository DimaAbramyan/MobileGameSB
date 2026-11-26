using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class ApplicationPauseTests
{
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    readonly List<UnityEngine.Object> objects = new();
    object manager, pause, player, joystick, previousLevel;
    GameObject window;
    Rigidbody2D body;
    float previousScale;

    static Type T(string name) => Type.GetType(name + ", Assembly-CSharp", true);
    static object Field(object obj, string name) => obj.GetType().GetField(name, Flags).GetValue(obj);
    static void Set(object obj, string name, object value) => obj.GetType().GetField(name, Flags).SetValue(obj, value);
    static object Get(object obj, string name) => obj.GetType().GetProperty(name, Flags).GetValue(obj);
    static object Call(object obj, string name, params object[] args)
    {
        foreach (var method in obj.GetType().GetMethods(Flags))
        {
            var parameters = method.GetParameters();
            if (method.Name != name || parameters.Length != args.Length) continue;
            bool match = true;
            for (int i = 0; i < args.Length; i++)
                if (args[i] != null && !parameters[i].ParameterType.IsInstanceOfType(args[i])) match = false;
            if (match) return method.Invoke(obj, args);
        }
        throw new MissingMethodException(name);
    }
    GameObject Object(string name, bool rect = false)
    {
        var go = rect ? new GameObject(name, typeof(RectTransform)) : new GameObject(name);
        objects.Add(go); return go;
    }
    ScriptableObject Asset(string name)
    {
        var asset = ScriptableObject.CreateInstance(T(name)); objects.Add(asset); return asset;
    }
    object PauseButton(string name)
    {
        var button = Object(name).AddComponent(T("Pause"));
        Set(button, "waveManager", manager); Set(button, "playerController", player); Set(button, "PauseTitle", window);
        return button;
    }
    [SetUp] public void Setup()
    {
        previousScale = Time.timeScale;
        previousLevel = T("LevelLoader").GetField("SelectedLevelConfig").GetValue(null);
        var level = Asset("LevelConfig");
        Set(level, "id", (int)T("LevelLoader").GetField("LevelIndex").GetValue(null));
        var placeholder = Object("Unstarted pause fixture wave"); placeholder.SetActive(false);
        Set(level, "waves", new[] { placeholder });
        T("LevelLoader").GetField("SelectedLevelConfig").SetValue(null, level);
        var battle = Object("Pause fixture battle"); battle.SetActive(false);
        manager = battle.AddComponent(T("WaveManager")); Set(manager, "enableDebugLogs", false);
        battle.SetActive(true); Set(manager, "canStartWaves", false);

        var stick = Object("Pause fixture joystick", true); stick.SetActive(false);
        joystick = stick.AddComponent(T("PlayerJoystick"));
        var handle = (RectTransform)Object("Pause fixture handle", true).transform; handle.SetParent(stick.transform, false);
        Set(joystick, "settings", Asset("PlayerJoystickSettings")); Set(joystick, "handle", handle);
        stick.SetActive(true);
        var ship = Object("Pause fixture player"); ship.SetActive(false);
        body = ship.AddComponent<Rigidbody2D>(); body.gravityScale = 0;
        player = ship.AddComponent(T("PlayerController"));
        Set(player, "joystick", joystick); Set(player, "movementMode", Enum.Parse(T("PlayerMovementMode"), "PhysicsTouch"));
        ship.SetActive(true); ((Behaviour)player).enabled = false;
        window = Object("Pause fixture window"); window.SetActive(false);
        pause = PauseButton("Pause fixture owner"); Set(manager, "battlePause", pause);
    }
    [TearDown] public void Cleanup()
    {
        T("LevelLoader").GetField("SelectedLevelConfig").SetValue(null, previousLevel);
        for (int i = objects.Count - 1; i >= 0; i--) if (objects[i] != null) UnityEngine.Object.DestroyImmediate(objects[i]);
        objects.Clear(); Time.timeScale = previousScale;
    }
    void AssertPaused()
    {
        Assert.That(Get(pause, "IsPaused"), Is.True);
        Assert.That(window.activeSelf, Is.True); Assert.That(Time.timeScale, Is.Zero);
    }
    [Test] public void FocusLossAndReturnRequireExplicitResume()
    {
        Call(pause, "OnApplicationFocus", false); AssertPaused();
        Call(pause, "PauseOff"); AssertPaused(); // Cannot resume while still unfocused.
        Call(pause, "OnApplicationFocus", true); AssertPaused();
        Call(pause, "PauseOff"); Assert.That(Time.timeScale, Is.EqualTo(1));
        Assert.That(window.activeSelf, Is.False);
    }
    [TestCase(true)] [TestCase(false)]
    public void RepeatedFocusAndPauseEventsPreserveOriginalTimeScale(bool focusFirst)
    {
        Time.timeScale = .4f;
        if (focusFirst) Call(pause, "OnApplicationFocus", false);
        else Call(pause, "OnApplicationPause", true);
        Call(pause, "OnApplicationFocus", false); Call(pause, "OnApplicationPause", true);
        Call(pause, "OnApplicationPause", true); Call(pause, "OnApplicationFocus", false); AssertPaused();
        Call(pause, "OnApplicationFocus", true); Call(pause, "PauseOff"); AssertPaused();
        Call(pause, "OnApplicationPause", false); AssertPaused();
        Call(pause, "OnApplicationPause", false); Call(pause, "OnApplicationFocus", true); AssertPaused();
        Call(pause, "PauseOff"); Assert.That(Time.timeScale, Is.EqualTo(.4f));
    }
    [Test] public void ManualPauseSurvivesSuspendAndResumeButtonsShareOwner()
    {
        Time.timeScale = .25f; Call(pause, "PauseOn");
        var resume = PauseButton("Legacy resume button");
        Call(resume, "PauseOn"); Call(pause, "OnApplicationPause", true);
        Call(pause, "OnApplicationFocus", false); Call(pause, "OnApplicationPause", false);
        Call(pause, "OnApplicationFocus", true); AssertPaused();
        Assert.That(Get(resume, "IsPaused"), Is.True);
        Call(resume, "PauseOff"); Assert.That(Time.timeScale, Is.EqualTo(.25f));
        Time.timeScale = .7f; Call(resume, "PauseOff"); Assert.That(Time.timeScale, Is.EqualTo(.7f));
    }
    [Test] public void PauseFreezesSlowMotionAndRestoresRemainingEffect()
    {
        Time.timeScale = .3f;
        Set(manager, "slowMotionRemaining", 2f); Set(manager, "appliedSlowTimeScale", .3f); Set(manager, "previousTimeScale", .8f);
        Call(pause, "OnApplicationPause", true);
        Call(manager, "TickWaveClearEffects", 1f);
        Assert.That(Field(manager, "slowMotionRemaining"), Is.EqualTo(2f)); AssertPaused();
        Call(pause, "OnApplicationPause", false); Call(pause, "PauseOff");
        Assert.That(Time.timeScale, Is.EqualTo(.3f));
        Call(manager, "TickWaveClearEffects", 1f);
        Assert.That(Field(manager, "slowMotionRemaining"), Is.EqualTo(1f));
        Call(manager, "TickWaveClearEffects", 1f);
        Assert.That(Time.timeScale, Is.EqualTo(.8f));
    }
    [Test] public void ExternalZeroTimeScaleIsNotReplacedWithOne()
    {
        Time.timeScale = 0f; Call(pause, "PauseOn"); Call(pause, "PauseOff");
        Assert.That(Time.timeScale, Is.Zero);
    }
    [Test] public void InitialWaveStartCannotOverrideLifecyclePause()
    {
        Call(pause, "OnApplicationFocus", false); Call(manager, "Start"); AssertPaused();
    }
    [Test] public void NonBattleScenesIgnoreLifecycleManualPauseAndBack()
    {
        Set(pause, "waveManager", null); Time.timeScale = .6f;
        Call(pause, "OnApplicationFocus", false); Call(pause, "OnApplicationPause", true);
        Call(pause, "PauseOn"); Call(pause, "OnApplicationFocus", true); Call(pause, "OnApplicationPause", false);
        Assert.That(Call(pause, "HandleBack"), Is.False);
        Assert.That(Get(pause, "IsPaused"), Is.False); Assert.That(window.activeSelf, Is.False);
        Assert.That(Time.timeScale, Is.EqualTo(.6f));
    }
    [TestCase("battleFailed")] [TestCase("battleCompleted")]
    public void FinishedBattlesDoNotOpenPause(string flag)
    {
        Set(manager, flag, true);
        Call(pause, "OnApplicationFocus", false); Call(pause, "OnApplicationPause", true);
        Assert.That(window.activeSelf, Is.False); Assert.That(Time.timeScale, Is.EqualTo(1f));
    }
    [Test] public void BackExplicitlyOpensAndClosesBattlePause()
    {
        Assert.That(Call(pause, "HandleBack"), Is.True); AssertPaused();
        Assert.That(Call(pause, "HandleBack"), Is.True);
        Assert.That(window.activeSelf, Is.False); Assert.That(Time.timeScale, Is.EqualTo(1f));
    }
    [Test] public void BackLeavesExistingUiCancelHandlerInControl()
    {
        var eventSystemType = Type.GetType("UnityEngine.EventSystems.EventSystem, UnityEngine.UI", true);
        var eventSystem = Object("Pause fixture event system").AddComponent(eventSystemType);
        var dropdown = Object("Existing dropdown", true);
        dropdown.AddComponent(Type.GetType("UnityEngine.UI.Dropdown, UnityEngine.UI", true));
        Call(eventSystem, "SetSelectedGameObject", dropdown);
        Assert.That(Call(pause, "HandleBack"), Is.False);
        Assert.That(window.activeSelf, Is.False); Assert.That(Time.timeScale, Is.EqualTo(1f));
    }
    void SeedInput()
    {
        Set(player, "movementTouchId", 5); Set(player, "activeTouchId", 6);
        Set(player, "hasDirectTouchAnchor", true); Set(player, "hasPreviousShipTouch", true);
        Set(player, "knockbackVelocity", Vector2.one); Set(player, "currentVelocity", Vector2.one);
        body.linearVelocity = Vector2.one; body.angularVelocity = 10f;
        Set(joystick, "isHeld", true); Set(joystick, "pointerId", 5);
        Set(joystick, "input", Vector2.one); Set(joystick, "normalizedDisplacement", Vector2.one);
    }
    void AssertInputReset()
    {
        Assert.That(Field(player, "movementTouchId"), Is.EqualTo(-1));
        Assert.That(Field(player, "activeTouchId"), Is.EqualTo(-1));
        Assert.That(Field(player, "hasDirectTouchAnchor"), Is.False);
        Assert.That(Field(player, "hasPreviousShipTouch"), Is.False);
        Assert.That(Get(player, "CurrentVelocity"), Is.EqualTo(Vector2.zero));
        Assert.That(Field(player, "knockbackVelocity"), Is.EqualTo(Vector2.zero));
        Assert.That(body.linearVelocity, Is.EqualTo(Vector2.zero)); Assert.That(body.angularVelocity, Is.Zero);
        Assert.That(Get(joystick, "IsHeld"), Is.False);
        Assert.That(Get(joystick, "InputDirection"), Is.EqualTo(Vector2.zero));
        Assert.That(Get(joystick, "NormalizedDisplacement"), Is.EqualTo(Vector2.zero));
    }
    [TestCase(true)] [TestCase(false)]
    public void FocusAndSuspendCancelAllPlayerInputWithoutReleaseGesture(bool focus)
    {
        int releases = 0; Action released = () => releases++;
        joystick.GetType().GetEvent("Released").AddEventHandler(joystick, released);
        SeedInput();
        Call(player, focus ? "OnApplicationFocus" : "OnApplicationPause", !focus);
        AssertInputReset(); Assert.That(releases, Is.Zero);
        Call(player, focus ? "OnApplicationFocus" : "OnApplicationPause", focus);
        AssertInputReset();
    }
    [Test] public void PausedPlayerUpdateCannotKeepAnOldTouchOrVelocity()
    {
        Call(pause, "PauseOn"); SeedInput(); Call(player, "Update"); AssertInputReset();
    }

    [Test] public void BattlePauseAndDefeatDriveTheExistingAudioService()
    {
        var audio = Activator.CreateInstance(T("AudioVolumeService"), Activator.CreateInstance(T("AudioVolumeSettings")));
        Set(pause, "audioService", audio); Set(manager, "audioService", audio);
        try
        {
            Call(pause, "PauseOn"); Call(pause, "PauseOn");
            Assert.That(Get(audio, "IsGameplaySfxBlocked"), Is.True);
            Call(pause, "PauseOff");
            Assert.That(Get(audio, "IsGameplaySfxBlocked"), Is.False);
            Call(pause, "PauseOn"); Call(manager, "MainHeroIsDead");
            Assert.That(Get(audio, "IsGameplaySfxBlocked"), Is.True);
            Assert.That(Get(pause, "IsPaused"), Is.False);
            Assert.That(window.activeSelf, Is.False);
            Call(pause, "PauseOff");
            Assert.That(Get(audio, "IsGameplaySfxBlocked"), Is.True);
        }
        finally { ((IDisposable)audio).Dispose(); }
    }
}

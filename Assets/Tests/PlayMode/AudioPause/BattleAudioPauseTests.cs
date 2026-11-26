using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using FMOD.Studio;
using FMODUnity;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed class BattleAudioPauseTests
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private object audio;
    private float previousScale;
    private EventReference loop, shot;
    private readonly List<GameObject> objects = new();

    private static Type T(string name) => Type.GetType(name + ", Assembly-CSharp", true);
    private static object Field(object target, string name) => target.GetType().GetField(name, Flags).GetValue(target);
    private static void Set(object target, string name, object value) => target.GetType().GetField(name, Flags).SetValue(target, value);
    private static object Call(object target, string name, params object[] args)
    {
        foreach (var method in target.GetType().GetMethods(Flags))
            if (method.Name == name && method.GetParameters().Length == args.Length)
                return method.Invoke(target, args);
        throw new MissingMethodException(name);
    }
    private bool Blocked => (bool)audio.GetType().GetProperty("IsGameplaySfxBlocked").GetValue(audio);
    private List<EventInstance> Instances(string name) => (List<EventInstance>)Field(audio, name);
    private GameObject Object(string name)
    {
        var go = new GameObject(name); objects.Add(go); return go;
    }
    private EventInstance PlayLoop() => (EventInstance)Call(audio, "PlaySfxLoop", loop, Vector3.zero);
    private void Flush() => Assert.That(RuntimeManager.StudioSystem.flushCommands(), Is.EqualTo(FMOD.RESULT.OK));
    private static float Volume(EventInstance instance)
    {
        Assert.That(instance.getVolume(out float volume), Is.EqualTo(FMOD.RESULT.OK)); return volume;
    }
    private static bool Paused(EventInstance instance)
    {
        Assert.That(instance.getPaused(out bool paused), Is.EqualTo(FMOD.RESULT.OK)); return paused;
    }
    private IEnumerator TickFor(float seconds)
    {
        float until = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < until) { yield return null; Call(audio, "Tick"); }
        Flush();
    }

    [UnitySetUp] public IEnumerator Setup()
    {
        previousScale = Time.timeScale;
        Time.timeScale = 1f;
        // These are existing shipped FMOD events, used in different service categories.
        var system = RuntimeManager.StudioSystem;
        float timeout = Time.realtimeSinceStartup + 10f;
        while (!RuntimeManager.HaveAllBanksLoaded && Time.realtimeSinceStartup < timeout) yield return null;
        Assert.That(RuntimeManager.HaveAllBanksLoaded, Is.True);
        loop = RuntimeManager.PathToEventReference("event:/FlameThrower");
        shot = RuntimeManager.PathToEventReference("event:/LaserShoot");
        audio = Activator.CreateInstance(T("AudioVolumeService"), Activator.CreateInstance(T("AudioVolumeSettings")));
        yield return null;
    }

    [TearDown] public void Cleanup()
    {
        for (int i = objects.Count - 1; i >= 0; i--)
            if (objects[i] != null) UnityEngine.Object.DestroyImmediate(objects[i]);
        objects.Clear();
        if (audio != null) ((IDisposable)audio).Dispose();
        Time.timeScale = previousScale;
    }

    [UnityTest] public IEnumerator IntenseSfxPauseImmediatelyAndRequestsDoNotAccumulate()
    {
        for (int i = 0; i < 48; i++) Call(audio, "PlaySfx", shot, Vector3.zero);
        var sustained = PlayLoop();
        Call(audio, "SetBattlePaused", true); Time.timeScale = 0;
        Flush();
        Assert.That(Paused(sustained), Is.True);
        foreach (var instance in Instances("sfxInstances"))
            if (instance.isValid()) Assert.That(Paused(instance), Is.True);
        int count = Instances("sfxInstances").Count;
        for (int i = 0; i < 100; i++) Call(audio, "PlaySfx", shot, Vector3.zero);
        Assert.That(Instances("sfxInstances").Count, Is.EqualTo(count));
        Assert.That(PlayLoop().isValid(), Is.False);
        yield return TickFor(.25f);
        for (int i = 0; i < 4; i++)
        {
            Call(audio, "SetBattlePaused", true); Call(audio, "SetBattlePaused", true); Flush();
            Assert.That(Paused(sustained), Is.True);
            Call(audio, "SetBattlePaused", false); Call(audio, "SetBattlePaused", false); Flush();
            Assert.That(Paused(sustained), Is.False);
        }
        Call(audio, "PlaySfx", shot, Vector3.zero);
        Assert.That(Instances("sfxInstances").Count, Is.GreaterThan(0));
    }

    [UnityTest] public IEnumerator LongSoundFreezesTimelineAndResumesSameInstance()
    {
        var sustained = PlayLoop(); yield return TickFor(.15f);
        Call(audio, "SetBattlePaused", true); Flush();
        Assert.That(Paused(sustained), Is.True);
        // FMOD's asynchronous mixer reports the final DSP block after the command flush.
        yield return TickFor(.2f); sustained.getTimelinePosition(out int before);
        yield return TickFor(.15f); sustained.getTimelinePosition(out int after);
        Assert.That(after, Is.EqualTo(before));
        Call(audio, "SetBattlePaused", false); Flush();
        Assert.That(Paused(sustained), Is.False);
        Assert.That(Instances("sfxLoopInstances")[0].handle, Is.EqualTo(sustained.handle));
        yield return TickFor(.15f); sustained.getTimelinePosition(out int resumed);
        Assert.That(resumed, Is.Not.EqualTo(after));
    }

    [UnityTest] public IEnumerator MusicDucksWithUnscaledTimeAndUsesLatestSettings()
    {
        Call(audio, "SetMusicVolume", 75);
        var music = (EventInstance)Call(audio, "PlayMusic", loop);
        Call(audio, "SetBattlePaused", true); Time.timeScale = 0;
        yield return TickFor(.1f);
        Assert.That(Volume(music), Is.GreaterThan(.3f).And.LessThan(.75f));
        yield return TickFor(.15f);
        Assert.That(Volume(music), Is.EqualTo(.3f).Within(.001f));
        Assert.That(Paused(music), Is.False);
        Call(audio, "SetBattlePaused", true); yield return TickFor(.25f);
        Assert.That(Volume(music), Is.EqualTo(.3f).Within(.001f));
        Call(audio, "SetMusicVolume", 35); Flush();
        Assert.That(Volume(music), Is.EqualTo(.14f).Within(.001f));
        Call(audio, "SetMusicMuted", true); Flush(); Assert.That(Volume(music), Is.Zero);
        Call(audio, "SetMusicMuted", false); Flush(); Assert.That(Volume(music), Is.EqualTo(.14f).Within(.001f));
        Call(audio, "SetBattlePaused", false); yield return TickFor(.25f);
        Assert.That(Volume(music), Is.EqualTo(.35f).Within(.001f));
        Assert.That(audio.GetType().GetProperty("MusicVolume").GetValue(audio), Is.EqualTo(35));
    }

    [UnityTest] public IEnumerator StopAndOwnerRemovalDuringPauseCannotResurrectLoops()
    {
        var owner = Object("Audio owner").AddComponent<AudioSource>();
        var owned = (EventInstance)Call(audio, "PlaySfxLoop", loop, Vector3.zero, owner);
        var stopped = PlayLoop();
        Call(audio, "SetBattlePaused", true); Flush();
        owner.enabled = false;
        Call(audio, "StopAndRelease", stopped);
        yield return TickFor(.1f);
        Assert.That(Instances("sfxLoopInstances"), Is.Empty);
        Call(audio, "SetBattlePaused", false); yield return TickFor(.1f);
        Assert.That(owned.isValid(), Is.False); Assert.That(stopped.isValid(), Is.False);
    }

    [UnityTest] public IEnumerator BattleEndAndMenuExitClearPausedPlaybackAndRestoreMusic()
    {
        var sustained = PlayLoop();
        var music = (EventInstance)Call(audio, "PlayMusic", loop);
        Call(audio, "SetBattlePaused", true); yield return TickFor(.25f);
        Call(audio, "EndBattlePlayback"); Call(audio, "SetBattlePaused", false);
        yield return TickFor(.25f);
        Assert.That(sustained.isValid(), Is.False); Assert.That(Blocked, Is.True);
        Assert.That(Volume(music), Is.EqualTo(1f).Within(.001f));
        Assert.That(PlayLoop().isValid(), Is.False);
        Call(audio, "StopAllPlayback"); Flush();
        var menuMusic = (EventInstance)Call(audio, "PlayMusic", loop); Flush();
        Assert.That(Volume(menuMusic), Is.EqualTo(1f));
        Call(audio, "BeginBattlePlayback"); Assert.That(Blocked, Is.False);
        Assert.That(PlayLoop().isValid(), Is.True);
    }

    [UnityTest] public IEnumerator PauseMenuButtonUsesUiCategoryAndLatestSfxVolume()
    {
        var title = Object("Pause audio window");
        var button = Object("Pause audio button").AddComponent<Button>(); button.transform.SetParent(title.transform);
        var owner = Object("Pause audio owner").AddComponent(T("Pause"));
        var database = ScriptableObject.CreateInstance(T("AudioDatabase"));
        try
        {
            Set(database, "buttonClick", shot); Set(owner, "audioService", audio);
            Set(owner, "audioDatabase", database); Set(owner, "PauseTitle", title);
            Call(owner, "BindButtonAudio"); Call(owner, "BindButtonAudio");
            Call(audio, "SetBattlePaused", true);
            button.onClick.Invoke(); Flush();
            Assert.That(Instances("uiInstances").Count, Is.EqualTo(1));
            var ui = Instances("uiInstances")[0]; Assert.That(Paused(ui), Is.False);
            Call(audio, "SetSfxVolume", 23); Flush();
            Assert.That(Volume(ui), Is.EqualTo(.23f).Within(.001f));
            Assert.That(Instances("sfxInstances"), Is.Empty);
            yield return null;
        }
        finally { UnityEngine.Object.DestroyImmediate(database); }
    }
}

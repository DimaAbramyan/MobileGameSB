using System;
using System.Collections.Generic;
using FMOD.Studio;
using FMODUnity;
using UnityEngine;
using STOP_MODE = FMOD.Studio.STOP_MODE;

[Serializable]
public sealed class AudioVolumeSettings
{
    [SerializeField, Range(0, 100)] private int musicVolume = 100;
    [SerializeField, Range(0, 100)] private int sfxVolume = 100;
    [SerializeField] private bool musicMuted;
    [SerializeField] private bool sfxMuted;

    public int MusicVolume
    {
        get => Mathf.Clamp(musicVolume, 0, 100);
        set => musicVolume = Mathf.Clamp(value, 0, 100);
    }

    public int SfxVolume
    {
        get => Mathf.Clamp(sfxVolume, 0, 100);
        set => sfxVolume = Mathf.Clamp(value, 0, 100);
    }

    public bool MusicMuted
    {
        get => musicMuted;
        set => musicMuted = value;
    }

    public bool SfxMuted
    {
        get => sfxMuted;
        set => sfxMuted = value;
    }

    public void Validate()
    {
        musicVolume = Mathf.Clamp(musicVolume, 0, 100);
        sfxVolume = Mathf.Clamp(sfxVolume, 0, 100);
    }
}

public sealed partial class AudioVolumeService : IDisposable, Zenject.ITickable
{
    private const float PauseMusicGain = 0.4f;
    private const float PauseFadeSeconds = 0.2f;
    private readonly AudioVolumeSettings settings;
    private readonly List<EventInstance> musicInstances = new();
    private readonly List<EventInstance> sfxLoopInstances = new();
    // Released one-shots remain valid until FMOD finishes playing them.
    private readonly List<EventInstance> sfxInstances = new();
    private readonly List<EventInstance> uiInstances = new();
    private readonly Dictionary<EventInstance, Behaviour> loopOwners = new();
    private bool battlePaused;
    private bool battleEnded;
    private float musicPauseGain = 1f;

    public bool IsGameplaySfxBlocked => battlePaused || battleEnded;

    public int MusicVolume => settings.MusicVolume;
    public int SfxVolume => settings.SfxVolume;
    public bool MusicMuted => settings.MusicMuted;
    public bool SfxMuted => settings.SfxMuted;

    public event Action SettingsChanged;

    public AudioVolumeService(AudioVolumeSettings settings)
    {
        this.settings = settings ?? throw new ArgumentNullException(nameof(settings));
        this.settings.Validate();
    }

    [Zenject.Inject]
    private void RestoreSettings(SaveManager saves)
    {
        musicSaves = saves;
        var saved = saves.ReadSettings();
        settings.MusicVolume = saved.musicVolume;
        settings.SfxVolume = saved.sfxVolume;
        settings.MusicMuted = saved.musicMuted;
        settings.SfxMuted = saved.sfxMuted;
        selectedBattleTrackId = saved.battleMusicId;
        InitializeBattleMusicLocalization();
    }

    public void SetMusicVolume(int value)
    {
        int clamped = Mathf.Clamp(value, 0, 100);
        if (settings.MusicVolume == clamped)
            return;

        settings.MusicVolume = clamped;
        ApplyVolume(musicInstances, GetMusicVolume01());
        ApplyBattleMusicVolumes();
        SettingsChanged?.Invoke();
    }

    public void SetSfxVolume(int value)
    {
        int clamped = Mathf.Clamp(value, 0, 100);
        if (settings.SfxVolume == clamped)
            return;

        settings.SfxVolume = clamped;
        ApplySfxVolume();
        SettingsChanged?.Invoke();
    }

    public void SetMusicMuted(bool muted)
    {
        if (settings.MusicMuted == muted)
            return;

        settings.MusicMuted = muted;
        ApplyVolume(musicInstances, GetMusicVolume01());
        ApplyBattleMusicVolumes();
        SettingsChanged?.Invoke();
    }

    public void SetSfxMuted(bool muted)
    {
        if (settings.SfxMuted == muted)
            return;

        settings.SfxMuted = muted;
        ApplySfxVolume();
        SettingsChanged?.Invoke();
    }

    public void PlaySfx(EventReference audio, Vector3 position)
    {
        if (IsGameplaySfxBlocked) return;
        PlayOneShot(audio, position, sfxInstances);
    }

    public void PlayUiSfx(EventReference audio, Vector3 position)
    {
        PlayOneShot(audio, position, uiInstances);
    }

    private void PlayOneShot(EventReference audio, Vector3 position, List<EventInstance> instances)
    {
        if (audio.IsNull
            || !RuntimeManager.IsInitialized
            || GetSfxVolume01() <= 0f)
        {
            return;
        }

        EventInstance instance = RuntimeManager.CreateInstance(audio);
        instance.set3DAttributes(RuntimeUtils.To3DAttributes(position));
        instance.setVolume(GetSfxVolume01());
        instance.start();
        instance.release();
        instances.Add(instance);
    }

    public EventInstance PlaySfxLoop(EventReference audio, Vector3 position)
    {
        return PlaySfxLoop(audio, position, null);
    }

    public EventInstance PlaySfxLoop(EventReference audio, Vector3 position, Behaviour owner)
    {
        if (IsGameplaySfxBlocked || audio.IsNull || !RuntimeManager.IsInitialized)
            return default;

        EventInstance instance = RuntimeManager.CreateInstance(audio);
        instance.set3DAttributes(RuntimeUtils.To3DAttributes(position));
        instance.setVolume(GetSfxVolume01());
        instance.start();
        sfxLoopInstances.Add(instance);
        if (owner != null) loopOwners.Add(instance, owner);
        return instance;
    }

    public EventInstance PlayMusic(EventReference audio)
    {
        if (audio.IsNull || !RuntimeManager.IsInitialized)
            return default;

        EventInstance instance = RuntimeManager.CreateInstance(audio);
        instance.setVolume(GetMusicVolume01());
        instance.start();
        musicInstances.Add(instance);
        return instance;
    }

    public void StopAndRelease(EventInstance instance)
    {
        bool gameplayLoop = sfxLoopInstances.Contains(instance);
        RemoveTrackedInstance(musicInstances, instance);
        RemoveTrackedInstance(sfxLoopInstances, instance);
        loopOwners.Remove(instance);

        if (!instance.isValid())
            return;

        // A paused event cannot advance its fadeout. Never leave an orphaned paused loop.
        instance.stop(IsGameplaySfxBlocked ? STOP_MODE.IMMEDIATE : STOP_MODE.ALLOWFADEOUT);
        instance.release();
        if (gameplayLoop && !IsGameplaySfxBlocked) sfxInstances.Add(instance);
    }

    public void SetBattlePaused(bool paused)
    {
        if (battleEnded || battlePaused == paused) return;
        battlePaused = paused;
        StopExpiredLoops();
        SetPaused(sfxInstances, paused);
        SetPaused(sfxLoopInstances, paused);
    }

    public void BeginBattlePlayback()
    {
        battleEnded = false;
    }

    public void EndBattlePlayback()
    {
        battleEnded = true;
        battlePaused = false;
        StopReleasedInstances(sfxInstances);
        StopAndReleaseAll(sfxLoopInstances);
        loopOwners.Clear();
    }

    public void Tick()
    {
        StopExpiredLoops();
        float target = battlePaused ? PauseMusicGain : 1f;
        float gain = Mathf.MoveTowards(musicPauseGain, target,
            (1f - PauseMusicGain) * Time.unscaledDeltaTime / PauseFadeSeconds);
        if (gain != musicPauseGain)
        {
            musicPauseGain = gain;
            ApplyVolume(musicInstances, GetMusicVolume01());
        }
        RemoveFinishedOneShots(sfxInstances);
        RemoveFinishedOneShots(uiInstances);
        TickBattleMusic(Time.unscaledDeltaTime);
    }

    private void StopExpiredLoops()
    {
        for (int i = sfxLoopInstances.Count - 1; i >= 0; i--)
        {
            var instance = sfxLoopInstances[i];
            if (!loopOwners.TryGetValue(instance, out var owner) || owner != null && owner.isActiveAndEnabled)
                continue;
            // Owner was destroyed/disabled, including while the battle was paused.
            if (instance.isValid()) { instance.stop(STOP_MODE.IMMEDIATE); instance.release(); }
            loopOwners.Remove(instance);
            sfxLoopInstances.RemoveAt(i);
        }
    }

    private void ApplySfxVolume()
    {
        float volume = GetSfxVolume01();
        ApplyVolume(sfxLoopInstances, volume);
        ApplyVolume(sfxInstances, volume);
        ApplyVolume(uiInstances, volume);
    }

    private static void SetPaused(List<EventInstance> instances, bool paused)
    {
        for (int i = instances.Count - 1; i >= 0; i--)
        {
            if (!instances[i].isValid()) { instances.RemoveAt(i); continue; }
            instances[i].setPaused(paused);
        }
    }

    private static void RemoveFinishedOneShots(List<EventInstance> instances)
    {
        for (int i = instances.Count - 1; i >= 0; i--)
            if (!instances[i].isValid()) instances.RemoveAt(i);
    }

    private static void StopReleasedInstances(List<EventInstance> instances)
    {
        foreach (var instance in instances)
            if (instance.isValid()) instance.stop(STOP_MODE.IMMEDIATE);
        instances.Clear();
    }

    public void StopAllPlayback()
    {
        StopBattleMusic();
        EndBattlePlayback();
        musicPauseGain = 1f;
        StopReleasedInstances(uiInstances);
        StopAndReleaseAll(musicInstances);

        if (RuntimeManager.IsInitialized)
        {
            RuntimeManager.StudioSystem.getBus(
                "bus:/",
                out FMOD.Studio.Bus masterBus);
            if (masterBus.isValid())
                masterBus.stopAllEvents(FMOD.Studio.STOP_MODE.IMMEDIATE);
        }

        AudioSource[] audioSources = UnityEngine.Object.FindObjectsByType<AudioSource>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);
        for (int i = 0; i < audioSources.Length; i++)
            audioSources[i].Stop();
    }

    public void Dispose()
    {
        StopAllPlayback();
        SettingsChanged = null;
        BattleMusicChanged = null;
        musicLocalization?.Dispose();
    }

    private float GetMusicVolume01()
    {
        return settings.MusicMuted ? 0f : settings.MusicVolume / 100f * musicPauseGain;
    }

    private float GetSfxVolume01()
    {
        return settings.SfxMuted ? 0f : settings.SfxVolume / 100f;
    }

    private static void ApplyVolume(
        List<EventInstance> instances,
        float volume)
    {
        for (int i = instances.Count - 1; i >= 0; i--)
        {
            EventInstance instance = instances[i];
            if (!instance.isValid())
            {
                instances.RemoveAt(i);
                continue;
            }

            instance.setVolume(volume);
        }
    }

    private static void RemoveTrackedInstance(
        List<EventInstance> instances,
        EventInstance target)
    {
        for (int i = instances.Count - 1; i >= 0; i--)
        {
            EventInstance instance = instances[i];
            if (!instance.isValid() || instance.handle == target.handle)
                instances.RemoveAt(i);
        }
    }

    private static void StopAndReleaseAll(List<EventInstance> instances)
    {
        for (int i = instances.Count - 1; i >= 0; i--)
        {
            EventInstance instance = instances[i];
            if (!instance.isValid())
                continue;

            instance.stop(FMOD.Studio.STOP_MODE.IMMEDIATE);
            instance.release();
        }

        instances.Clear();
    }
}

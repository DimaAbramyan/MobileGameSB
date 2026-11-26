using System;
using FMOD.Studio;
using FMODUnity;
using UnityEngine;

public sealed partial class AudioVolumeService
{
    [Zenject.InjectOptional] private BattleMusicCatalog battleMusicCatalog;
    private SaveManager musicSaves;
    private readonly BattleMusicVoice[] battleVoices = new BattleMusicVoice[2];
    private readonly BattleMusicTrack[] voiceTracks = new BattleMusicTrack[2];
    private readonly float[] voiceWeights = new float[2];
    private readonly float[] fadeFrom = new float[2];
    private string selectedBattleTrackId;
    private BattleMusicTrack pendingBattleTrack;
    private BattleMusicVoice pendingBattleVoice;
    private UnityEngine.Object battleMusicOwner;
    private float fadeElapsed, fadeDuration;
    private int fadeTarget = -1;
    private bool collapsing;
    private EventReference legacyBattleMusic;
    private EventInstance legacyBattleInstance;
    private bool hasBattleMusicLease;
    private int musicLeaseVersion;
    private BattleMusicTableProvider musicLocalization;
    private void InitializeBattleMusicLocalization()
    {
        if (battleMusicCatalog != null && UnityEngine.Localization.Settings.LocalizationSettings.HasSettings)
            musicLocalization = new BattleMusicTableProvider(battleMusicCatalog);
    }
    public event Action BattleMusicChanged;
    public BattleMusicCatalog BattleMusicCatalog => battleMusicCatalog;
    public string SelectedBattleTrackId => battleMusicCatalog?.Find(selectedBattleTrackId)?.id ?? battleMusicCatalog?.Default?.id;
    public bool HasBattleMusicError { get; private set; }
    public int BattleMusicVoiceCount => (battleVoices[0]?.IsPlaying == true ? 1 : 0) + (battleVoices[1]?.IsPlaying == true ? 1 : 0);
    public bool IsBattleMusicCrossfading => fadeTarget >= 0;
    public float EffectiveMusicGain => GetMusicVolume01();

    // An old scene's OnDestroy cannot stop music acquired by a newer level presentation.
    public IDisposable BeginBattleMusic(UnityEngine.Object owner, EventReference fallback)
    {
        if (owner == null) throw new ArgumentNullException(nameof(owner));
        StopBattleMusic();
        battleMusicOwner = owner; hasBattleMusicLease = true; legacyBattleMusic = fallback;
        QueueSelectedBattleMusic();
        return new BattleMusicLease(this, owner, ++musicLeaseVersion);
    }
    private sealed class BattleMusicLease : IDisposable
    {
        private AudioVolumeService audio;
        private readonly UnityEngine.Object owner;
        private readonly int version;
        public BattleMusicLease(AudioVolumeService audio, UnityEngine.Object owner, int version)
        { this.audio = audio; this.owner = owner; this.version = version; }
        public void Dispose()
        {
            if (audio != null && version == audio.musicLeaseVersion && ReferenceEquals(audio.battleMusicOwner, owner)) audio.StopBattleMusic();
            audio = null;
        }
    }

    public bool SelectBattleTrack(string id, out string reason)
    {
        var track = battleMusicCatalog?.Find(id);
        reason = "Battle music stream is missing, damaged or not configured: " + id;
        if (track == null || !track.IsPlayable) return false;
        BattleMusicVoice prepared = null;
        // Validate the decoder before changing the selection or save. Opening a stream reads its header/buffer,
        // not the full composition; the old channel keeps playing until the new stream is ready.
        if (Application.isPlaying && !BattleMusicVoice.TryOpen(track, out prepared, out reason))
        { HasBattleMusicError = true; BattleMusicChanged?.Invoke(); return false; }
        HasBattleMusicError = false;
        selectedBattleTrackId = id;
        if (musicSaves != null)
        {
            if (musicSaves.PersistenceStatus == SavePersistenceStatus.ReadOnly)
                Debug.LogWarning("Battle music selection applies to this session only: profile is read-only.");
            else if (!musicSaves.UpdateSettings(s => s.battleMusicId = id, true))
                Debug.LogWarning("Battle music selection is pending a save retry.");
        }
        if (hasBattleMusicLease) RequestBattleTrack(track, prepared);
        else prepared?.Dispose();
        BattleMusicChanged?.Invoke(); reason = null; return true;
    }
    private void QueueSelectedBattleMusic()
    {
        if (!string.IsNullOrEmpty(selectedBattleTrackId) && battleMusicCatalog?.Find(selectedBattleTrackId) == null)
            Debug.LogWarning("Saved battle music ID is unavailable; using the catalog default: " + selectedBattleTrackId);
        var track = battleMusicCatalog?.Find(SelectedBattleTrackId);
        if (track != null && track.IsPlayable
            && BattleMusicVoice.TryOpen(track, out var prepared, out _))
        { HasBattleMusicError = false; RequestBattleTrack(track, prepared); return; }
        HasBattleMusicError = true;
        Debug.LogWarning("Selected battle music is unavailable; retaining the configured level music.");
        if (!legacyBattleInstance.isValid()) legacyBattleInstance = PlayMusic(legacyBattleMusic);
    }
    private void RequestBattleTrack(BattleMusicTrack track, BattleMusicVoice prepared)
    {
        pendingBattleVoice?.Dispose(); pendingBattleVoice = prepared; pendingBattleTrack = track;
        if (fadeTarget < 0) TryStartPendingBattleTrack();
        else if (voiceTracks[fadeTarget]?.id != track.id && !collapsing)
        {
            // Fade to one existing voice before reusing its silent partner for a rapid third selection.
            StartBattleFade(voiceWeights[0] >= voiceWeights[1] ? 0 : 1, .08f, true);
        }
    }
    private void TryStartPendingBattleTrack()
    {
        var track = pendingBattleTrack;
        if (track == null) return;
        int current = voiceWeights[0] > 0f ? 0 : voiceWeights[1] > 0f ? 1 : -1;
        if (current >= 0 && voiceTracks[current]?.id == track.id)
        { ClearPendingBattleTrack(); return; }
        if (pendingBattleVoice == null || !pendingBattleVoice.Play(out _))
        {
            ClearPendingBattleTrack(); HasBattleMusicError = true;
            Debug.LogWarning("Cannot start selected battle music; previous music retained.");
            if (BattleMusicVoiceCount == 0 && !legacyBattleInstance.isValid()) legacyBattleInstance = PlayMusic(legacyBattleMusic);
            BattleMusicChanged?.Invoke(); return;
        }
        int next = current == 0 ? 1 : 0;
        battleVoices[next]?.Dispose(); battleVoices[next] = pendingBattleVoice; pendingBattleVoice = null;
        voiceTracks[next] = track; voiceWeights[next] = 0f;
        if (legacyBattleInstance.isValid()) { StopAndRelease(legacyBattleInstance); legacyBattleInstance = default; }
        pendingBattleTrack = null;
        if (current < 0) { voiceWeights[next] = 1f; ApplyBattleMusicVolumes(); }
        else StartBattleFade(next, battleMusicCatalog.CrossfadeSeconds, false);
    }
    private void ClearPendingBattleTrack()
    { pendingBattleVoice?.Dispose(); pendingBattleVoice = null; pendingBattleTrack = null; }
    private void StartBattleFade(int target, float duration, bool collapse)
    {
        fadeTarget = target; fadeElapsed = 0f; fadeDuration = duration; collapsing = collapse;
        fadeFrom[0] = voiceWeights[0]; fadeFrom[1] = voiceWeights[1];
    }
    private void TickBattleMusic(float unscaledDeltaTime)
    {
        if (hasBattleMusicLease && battleMusicOwner == null) { StopBattleMusic(); return; }
        if (fadeTarget >= 0)
        {
            fadeElapsed += Mathf.Max(0f, unscaledDeltaTime);
            float t = Mathf.Clamp01(fadeElapsed / fadeDuration);
            for (int i = 0; i < 2; i++) voiceWeights[i] = Mathf.Lerp(fadeFrom[i], i == fadeTarget ? 1f : 0f, t);
            if (t >= 1f)
            {
                int stopped = 1 - fadeTarget;
                battleVoices[stopped]?.Dispose(); battleVoices[stopped] = null; voiceTracks[stopped] = null;
                if (!collapsing && pendingBattleTrack?.id == voiceTracks[fadeTarget]?.id) ClearPendingBattleTrack();
                fadeTarget = -1; collapsing = false;
            }
        }
        if (fadeTarget < 0 && pendingBattleTrack != null) TryStartPendingBattleTrack();
        ApplyBattleMusicVolumes();
    }
    private void ApplyBattleMusicVolumes()
    {
        float volume = GetMusicVolume01();
        for (int i = 0; i < 2; i++) battleVoices[i]?.SetVolume(volume * voiceWeights[i] * (voiceTracks[i]?.gain ?? 0f));
    }
    private void StopBattleMusic()
    {
        hasBattleMusicLease = false; battleMusicOwner = null; ClearPendingBattleTrack();
        fadeTarget = -1; collapsing = false;
        for (int i = 0; i < 2; i++)
        { battleVoices[i]?.Dispose(); battleVoices[i] = null; voiceWeights[i] = 0f; voiceTracks[i] = null; }
        if (legacyBattleInstance.isValid()) { StopAndRelease(legacyBattleInstance); legacyBattleInstance = default; }
    }
}

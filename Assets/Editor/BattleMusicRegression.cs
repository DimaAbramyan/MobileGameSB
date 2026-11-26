using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

public static class BattleMusicRegression
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static void Check(bool value, string reason) { if (!value) throw new InvalidOperationException(reason); }
    private static void Near(float value, float expected, string reason)
        => Check(Mathf.Abs(value - expected) < .002f, reason + $": {value} != {expected}");
    private static void Set(object target, string field, object value) => target.GetType().GetField(field, Flags).SetValue(target, value);
    private static T Field<T>(object target, string field) => (T)target.GetType().GetField(field, Flags).GetValue(target);
    public static void Preflight()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            throw new InvalidOperationException("Music tests require idle Edit Mode.");
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Unsaved scene: " + SceneManager.GetSceneAt(i).path);
        var stage = PrefabStageUtility.GetCurrentPrefabStage();
        if (stage != null) throw new InvalidOperationException("Close Prefab Stage before music tests: " + stage.assetPath);
    }
    private sealed class Fixture : IDisposable
    {
        public readonly string root;
        public readonly SaveManager saves;
        public readonly AudioVolumeSettings settings = new();
        public readonly AudioVolumeService audio;
        public readonly BattleMusicCatalog catalog;
        public readonly List<UnityEngine.Object> owned = new();
        public readonly Zenject.DiContainer container = new();
        private readonly float timeScale = Time.timeScale;
        public Fixture(string root = null)
        {
            this.root = root ?? Path.Combine(Path.GetTempPath(), "BattleMusicTests", Guid.NewGuid().ToString("N"));
            saves = new SaveManager(this.root);
            catalog = ScriptableObject.CreateInstance<BattleMusicCatalog>(); owned.Add(catalog);
            catalog.translations = new[] { new BattleMusicCatalog.Translation { code = "en", title = "Battle music", credits = "Music credits", unavailable = "Unavailable" },
                new BattleMusicCatalog.Translation { code = "ru", title = "Боевая музыка", credits = "Авторы музыки", unavailable = "Недоступно" } };
            var tracks = new List<BattleMusicTrack>();
            for (int i = 0; i < 3; i++)
            {
                Directory.CreateDirectory(this.root);
                string path = Path.Combine(this.root, "fixture-" + i + ".wav");
                using (var writer = new BinaryWriter(File.Create(path)))
                {
                    writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); writer.Write(36 + 8820);
                    writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); writer.Write(16);
                    writer.Write((short)1); writer.Write((short)1); writer.Write(44100); writer.Write(88200);
                    writer.Write((short)2); writer.Write((short)16); writer.Write(System.Text.Encoding.ASCII.GetBytes("data")); writer.Write(8820);
                    writer.Write(new byte[8820]);
                }
                var track = new BattleMusicTrack { id = "fixture-" + i, title = "Track " + i, author = "Fixture author", streamingPath = "fixture.wav",
                    gain = 1f / (i + 1), sourceUrl = "https://example.com/source", license = "CC0",
                    licenseUrl = "https://creativecommons.org/publicdomain/zero/1.0/", attribution = "Fixture music attribution " + i };
                Set(track, "resolvedStreamPath", path); tracks.Add(track);
            }
            Set(catalog, "tracks", tracks); Set(catalog, "defaultTrackId", tracks[0].id);
            audio = new AudioVolumeService(settings);
            container.Bind<SaveManager>().FromInstance(saves); container.Bind<BattleMusicCatalog>().FromInstance(catalog);
            container.Bind<AudioVolumeService>().FromInstance(audio); container.Inject(audio);
        }
        public GameObject Go(string name, bool active = true)
        { var go = new GameObject(name, typeof(RectTransform)); go.SetActive(active); owned.Add(go); return go; }
        public BattleMusicVoice[] Voices => Field<BattleMusicVoice[]>(audio, "battleVoices");
        public IEnumerator TickFor(float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            do { audio.Tick(); yield return null; } while (Time.realtimeSinceStartup < until);
            audio.Tick();
        }
        public void Dispose()
        {
            audio.Dispose(); Time.timeScale = timeScale;
            for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) UnityEngine.Object.DestroyImmediate(owned[i]);
        }
    }
    public static void CatalogAndProvenance()
    {
        var catalog = BattleMusicCatalog.LoadConfigured();
        try
        {
            Check(catalog != null && catalog.Validate(out _), "Configured music catalog is invalid");
            Check(catalog.Tracks.Count == 7, "Expected exactly seven selected compositions");
            var names = new HashSet<string>();
            foreach (var track in catalog.Tracks)
            {
                Check(names.Add(track.id) && track.IsPlayable && track.clip != null, "Invalid/duplicate/missing stream: " + track.id);
                Check(track.clip.length > 180f && track.gain > 0 && track.gain <= 1 && !string.IsNullOrWhiteSpace(track.attribution), "Invalid track duration/gain/credits");
                using var hash = System.Security.Cryptography.SHA256.Create();
                string sha = BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(track.StreamPath))).Replace("-", "").ToLowerInvariant();
                Check(sha == track.originalSha256, "Audio original changed: " + track.title);
            }
            Check(catalog.Tracks[5].title == "Foggy Day (feat. Sub-d)" && catalog.Tracks[5].attribution.Contains("Sub-d"), "Featured artist credit lost");
        }
        finally { if (catalog != null) UnityEngine.Object.DestroyImmediate(catalog); }
    }
    public static void SaveSelectionAndVolumeIsolation()
    {
        using var f = new Fixture(); f.audio.SetMusicVolume(37);
        Check(f.audio.SelectBattleTrack("fixture-1", out _), "Cannot select track");
        Check(f.audio.MusicVolume == 37 && f.saves.ReadSettings().musicVolume == 100, "Selecting music changed persisted/user volume");
        using var reload = new Fixture(f.root);
        Check(reload.audio.SelectedBattleTrackId == "fixture-1", "Track selection did not survive service/profile reload");
        Check(reload.audio.BattleMusicVoiceCount == 0, "Selecting in menu started battle music");
    }
    public static void MissingAndDamagedClips()
    {
        using var f = new Fixture();
        string previous = f.audio.SelectedBattleTrackId;
        Set(f.catalog.Tracks[1], "resolvedStreamPath", Path.Combine(f.root, "missing.wav"));
        Check(!f.audio.SelectBattleTrack("fixture-1", out _) && !f.audio.SelectBattleTrack("missing-id", out _), "Missing clip/ID was accepted");
        f.catalog.Tracks[2].streamingPath = "../invalid.wav";
        Check(!f.audio.SelectBattleTrack("fixture-2", out _), "Invalid stream path was accepted");
        Check(f.audio.SelectedBattleTrackId == previous && string.IsNullOrEmpty(f.saves.ReadSettings().battleMusicId), "Invalid selection changed save state");
    }
    public static void LocalizationUsesExistingDatabase()
    {
        var previous = LocalizationSettings.StringDatabase.TableProvider;
        using (var f = new Fixture())
        {
            var provider = LocalizationSettings.StringDatabase.TableProvider;
            Check(provider is BattleMusicTableProvider, "Music table provider was not registered");
            var locale = UnityEngine.Localization.Locale.CreateLocale("ru");
            try
            {
                var operation = provider.ProvideTableAsync<StringTable>(BattleMusicTableProvider.TableName, locale);
                Check(operation.IsValid() && operation.Result.GetEntry("audio.battle_music").Value == "Боевая музыка", "Localized music label is missing");
                UnityEngine.AddressableAssets.Addressables.Release(operation);
            }
            finally { UnityEngine.Object.DestroyImmediate(locale); }
        }
        Check(ReferenceEquals(LocalizationSettings.StringDatabase.TableProvider, previous), "Disposal changed another localization provider");
    }
    public static IEnumerator PlayCrossfadePauseVolumeAndLoop()
    {
        using var f = new Fixture(); f.audio.BeginBattlePlayback();
        using var lease = f.audio.BeginBattleMusic(f.Go("Battle presentation fixture"), default);
        yield return f.TickFor(.15f);
        Check(f.audio.BattleMusicVoiceCount == 1 && f.Voices[0].Loop, "Initial battle track did not loop/play");
        f.audio.SetBattlePaused(true); Time.timeScale = 0;
        yield return f.TickFor(.25f); Near(f.audio.EffectiveMusicGain, .4f, "Pause music gain");
        Check(f.audio.IsGameplaySfxBlocked, "Pause stopped blocking gameplay SFX");
        Check(f.audio.SelectBattleTrack("fixture-1", out _), "Paused selection failed");
        yield return f.TickFor(.15f); f.audio.SetMusicVolume(36);
        yield return f.TickFor(.8f);
        Check(f.audio.BattleMusicVoiceCount == 1 && !f.audio.IsBattleMusicCrossfading, "Crossfade left simultaneous music voices");
        var playing = f.Voices[0]?.IsPlaying == true ? f.Voices[0] : f.Voices[1];
        Near(playing.Volume, .36f * .4f * .5f, "Volume/track gain/pause/crossfade did not compose");
        Check(f.saves.ReadSettings().musicVolume == 100 && f.audio.MusicVolume == 36, "Crossfade changed stored volume");
        f.audio.SetBattlePaused(false); yield return f.TickFor(.3f);
        Near(playing.Volume, .36f * .5f, "Resume did not restore user volume");
        Check(playing.IsPlaying && playing.Loop && !f.audio.IsGameplaySfxBlocked, "Short composition failed to repeat/resume");
        f.audio.SetMusicMuted(true); Near(playing.Volume, 0f, "Music mute ignored stream voice");
        f.audio.SetMusicMuted(false); Near(playing.Volume, .18f, "Music unmute changed track gain");
    }
    public static IEnumerator PlayRapidSwitchesAndSceneOwnership()
    {
        using var f = new Fixture(); var owner = f.Go("Level one");
        var first = f.audio.BeginBattleMusic(owner, default);
        Check(f.audio.SelectBattleTrack("fixture-1", out _), "Select second"); yield return f.TickFor(.12f);
        Check(f.audio.SelectBattleTrack("fixture-2", out _), "Select third");
        for (float end = Time.realtimeSinceStartup + 1.2f; Time.realtimeSinceStartup < end;)
        {
            f.audio.Tick();
            Check(f.audio.BattleMusicVoiceCount <= 2, "Rapid switching created a third BGM voice");
            var weights = Field<float[]>(f.audio, "voiceWeights"); Near(weights[0] + weights[1], 1f, "Rapid switching changed envelope sum");
            yield return null;
        }
        Check(f.audio.BattleMusicVoiceCount == 1 && f.audio.SelectedBattleTrackId == "fixture-2", "Rapid switching lost the last choice");
        using var next = f.audio.BeginBattleMusic(f.Go("Level two"), default);
        first.Dispose(); Check(f.audio.BattleMusicVoiceCount == 1, "Old scene stopped the next level's music");
        next.Dispose(); Check(f.audio.BattleMusicVoiceCount == 0, "Returning to menu retained battle music");
        var same1 = f.audio.BeginBattleMusic(owner, default); using var same2 = f.audio.BeginBattleMusic(owner, default);
        same1.Dispose(); Check(f.audio.BattleMusicVoiceCount == 1, "Old lease for same owner stopped new music");
    }
    public static IEnumerator PlayExistingAudioPanelAndCredits()
    {
        using var f = new Fixture();
        var canvasHost = f.Go("Audio settings fixture canvas"); canvasHost.AddComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        canvasHost.AddComponent<CanvasScaler>(); canvasHost.AddComponent<GraphicRaycaster>();
        var host = f.Go("Existing Audio section", false); var rect = host.GetComponent<RectTransform>(); rect.SetParent(canvasHost.transform, false);
        rect.sizeDelta = new Vector2(800, 350);
        var music = f.Go("Music slider").AddComponent<Slider>(); music.transform.SetParent(rect, false);
        var sound = f.Go("SFX slider").AddComponent<Slider>(); sound.transform.SetParent(rect, false);
        var component = host.AddComponent<PauseAudioSettings>();
        Set(component, "musicSlider", music); Set(component, "soundSlider", sound); f.container.Inject(component);
        host.SetActive(true); Time.timeScale = 0;
        yield return null; yield return null;
        var view = host.GetComponentInChildren<BattleMusicSettingsView>(); Check(view != null, "Existing Audio section did not create a music selector");
        var dropdown = view.GetComponentInChildren<TMP_Dropdown>(true);
        Check(dropdown.options.Count == f.catalog.Tracks.Count, "Dropdown is not catalog-driven");
        dropdown.value = 2; Check(f.audio.SelectedBattleTrackId == "fixture-2", "Touch/dropdown choice did not reach audio service");
        Check(dropdown.options[2].text.Contains("✓"), "Selected item has no indicator");
        var credits = view.transform.Find("Attribution/Viewport/Credits").GetComponent<TMP_Text>();
        Check(credits.text.Contains("Fixture music attribution 0") && credits.text.Contains("Fixture music attribution 2"), "Required credits omitted");
        music.value = 42; Check(f.audio.MusicVolume == 42, "Music selector broke the existing volume slider");
        host.SetActive(false); host.SetActive(true); yield return null;
        Check(host.GetComponentsInChildren<BattleMusicSettingsView>(true).Length == 1, "Reopening settings duplicated the selector");
    }
    public static IEnumerator PlayLegacySettingsAdapter()
    {
        bool hadKey = PlayerPrefs.HasKey("MusicVol"); float previous = PlayerPrefs.GetFloat("MusicVol");
        try
        {
            using var f = new Fixture();
            f.audio.SetMusicVolume(37);
            var root = f.Go("Legacy Settings", false); ((RectTransform)root.transform).sizeDelta = new Vector2(800, 600);
            var sliderHost = f.Go("Existing music slider", false); sliderHost.transform.SetParent(root.transform, false);
            var slider = sliderHost.AddComponent<Slider>();
            var adapter = sliderHost.AddComponent<Sound>(); adapter.volumeParameter = "MusicVol"; adapter.slider = slider;
            f.container.Inject(adapter); sliderHost.SetActive(true); root.SetActive(true);
            yield return null;
            Near(slider.value, .37f, "Legacy settings did not restore shared BGM volume");
            Check(root.GetComponentsInChildren<BattleMusicSettingsView>(true).Length == 1, "Legacy Settings has no catalog selector");
            slider.value = .61f; root.SetActive(false);
            Check(f.audio.MusicVolume == 61 && f.saves.ReadSettings().musicVolume == 61, "Legacy settings did not save common BGM volume");
            root.SetActive(true); yield return null;
            Check(root.GetComponentsInChildren<BattleMusicSettingsView>(true).Length == 1, "Legacy Settings duplicated the selector");
        }
        finally { if (hadKey) PlayerPrefs.SetFloat("MusicVol", previous); else PlayerPrefs.DeleteKey("MusicVol"); }
    }
    public static IEnumerator PlayAllOriginalStreams()
    {
        using var f = new Fixture();
        var catalog = BattleMusicCatalog.LoadConfigured(); f.owned.Add(catalog); Set(f.audio, "battleMusicCatalog", catalog);
        foreach (var track in catalog.Tracks)
        {
            Check(f.audio.SelectBattleTrack(track.id, out string reason), "Original decoder rejected " + track.title + ": " + reason);
            using var lease = f.audio.BeginBattleMusic(f.Go("Battle with " + track.title), default);
            yield return f.TickFor(.1f);
            var voice = f.Voices[0]?.IsPlaying == true ? f.Voices[0] : f.Voices[1];
            Check(voice != null && voice.Loop && voice.Length > 180000, "Original stream failed: " + track.title);
        }
    }
    public static void PlayDamagedStreamRetainsSelection()
    {
        using var f = new Fixture();
        using var lease = f.audio.BeginBattleMusic(f.Go("Battle with damaged selection"), default);
        string previous = f.audio.SelectedBattleTrackId;
        string path = Field<string>(f.catalog.Tracks[1], "resolvedStreamPath"); File.WriteAllBytes(path, new byte[1024]);
        Check(!f.audio.SelectBattleTrack("fixture-1", out _), "Damaged audio stream was accepted");
        Check(f.audio.SelectedBattleTrackId == previous && f.audio.BattleMusicVoiceCount == 1
            && string.IsNullOrEmpty(f.saves.ReadSettings().battleMusicId), "Damaged selection interrupted music or changed the save");
    }
}


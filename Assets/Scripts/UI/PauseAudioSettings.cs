using UnityEngine;
using UnityEngine.UI;
using Zenject;

public sealed class PauseAudioSettings : MonoBehaviour
{
    [SerializeField] private Slider musicSlider;
    [SerializeField] private Slider soundSlider;
    [Inject] private AudioVolumeService audio;
    [Inject] private SaveManager saves;
    private bool changed;
    private bool bound;
    [Inject]
    private void Construct(AudioVolumeService service, SaveManager persistence)
    {
        audio = service; saves = persistence;
        if (isActiveAndEnabled) OnEnable();
    }
    private void OnEnable()
    {
        if (bound) return;
        if (audio == null || musicSlider == null || soundSlider == null) return;
        Configure(musicSlider); Configure(soundSlider);
        if (audio.BattleMusicCatalog != null)
            BattleMusicSettingsView.Create((RectTransform)transform, audio, GetComponentInChildren<TMPro.TMP_Text>(true));
        Refresh();
        musicSlider.onValueChanged.AddListener(Music);
        soundSlider.onValueChanged.AddListener(Sound);
        audio.SettingsChanged += Refresh;
        bound = true;
    }
    private static void Configure(Slider slider) { slider.minValue = 0; slider.maxValue = 100; slider.wholeNumbers = true; }
    private void Refresh() { musicSlider.SetValueWithoutNotify(audio.MusicVolume); soundSlider.SetValueWithoutNotify(audio.SfxVolume); }
    private void Music(float value) { audio.SetMusicVolume(Mathf.RoundToInt(value)); changed = true; }
    private void Sound(float value) { audio.SetSfxVolume(Mathf.RoundToInt(value)); changed = true; }
    private void OnDisable()
    {
        if (bound)
        {
            musicSlider.onValueChanged.RemoveListener(Music); soundSlider.onValueChanged.RemoveListener(Sound);
            audio.SettingsChanged -= Refresh; bound = false;
        }
        Save();
    }
    private void OnApplicationPause(bool paused) { if (paused) Save(); }
    private void Save()
    {
        if (!changed || saves == null) return;
        if (saves.PersistenceStatus == SavePersistenceStatus.ReadOnly)
        { Debug.LogWarning("Audio settings apply for this session only: profile is read-only.", this); return; }
        bool saved = saves.UpdateSettings(s => { s.musicVolume = audio.MusicVolume; s.sfxVolume = audio.SfxVolume; }, true);
        changed = false;
        if (!saved) Debug.LogWarning("Audio settings are pending a save retry.", this);
    }
}

using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.UI;
using Zenject;

public class Sound : MonoBehaviour
{
    public string volumeParameter = "Master Volume";
    public AudioMixer mixer;
    public Slider slider;

    private float _volumeValue;
    private const float _multiplier = 20f;
    private AudioVolumeService audioService;
    private SaveManager saves;
    private bool sharedBound, changed;
    [Inject]
    private void Construct([InjectOptional] AudioVolumeService service, [InjectOptional] SaveManager persistence)
    {
        audioService = service; saves = persistence;
        if (isActiveAndEnabled) BindSharedMusic();
    }
    private void Awake()
    {
        slider.onValueChanged.AddListener(HandleSliderValueChanged);
        if (sharedBound) { RefreshShared(); return; }
        _volumeValue = PlayerPrefs.GetFloat(volumeParameter, Mathf.Log10(slider.value) * _multiplier);
        slider.SetValueWithoutNotify(Mathf.Pow(10f, _volumeValue / _multiplier));
    }

    private void HandleSliderValueChanged(float value)
    {
        _volumeValue = Mathf.Log10(Mathf.Max(.0001f, value)) * _multiplier;
        if (sharedBound)
        {
            audioService.SetMusicVolume(Mathf.RoundToInt(value * 100f)); changed = true;
        }
        else if (mixer != null) mixer.SetFloat(volumeParameter, _volumeValue);
    }

    private void Start()
    {
        // This is the existing serialized music-mixer parameter used by Settings and the legacy pause prefab.
        if (volumeParameter != "MusicVol") return;
        if (audioService == null)
        {
            var context = ProjectContext.Instance;
            audioService = context.Container.Resolve<AudioVolumeService>();
            saves = context.Container.Resolve<SaveManager>();
        }
        BindSharedMusic();
    }
    private void OnEnable() { if (audioService != null) BindSharedMusic(); }
    private void BindSharedMusic()
    {
        if (sharedBound || audioService == null || slider == null || volumeParameter != "MusicVol") return;
        sharedBound = true; audioService.SettingsChanged += RefreshShared;
        slider.minValue = 0f; slider.maxValue = 1f; slider.wholeNumbers = false; RefreshShared();
        var parent = slider.transform.parent as RectTransform;
        if (parent == null || audioService.BattleMusicCatalog == null || parent.GetComponentInChildren<BattleMusicSettingsView>(true) != null) return;
        var go = new GameObject("Battle Music Audio Settings", typeof(RectTransform));
        var rect = (RectTransform)go.transform; rect.SetParent(parent, false);
        var source = (RectTransform)slider.transform;
        rect.anchorMin = source.anchorMin; rect.anchorMax = source.anchorMax; rect.pivot = new Vector2(.5f, 1f);
        rect.sizeDelta = new Vector2(Mathf.Max(400f, source.rect.width * source.localScale.x), 0f);
        rect.anchoredPosition = source.anchoredPosition + Vector2.down * (source.rect.height * source.localScale.y * .5f + 16f);
        BattleMusicSettingsView.Create(rect, audioService, null);
    }
    private void RefreshShared() => slider.SetValueWithoutNotify(audioService.MusicVolume / 100f);

    private void OnDisable()
    {
        PlayerPrefs.SetFloat(volumeParameter, _volumeValue);
        if (sharedBound) audioService.SettingsChanged -= RefreshShared;
        sharedBound = false;
        if (changed && saves != null)
        {
            if (saves.PersistenceStatus == SavePersistenceStatus.ReadOnly)
                Debug.LogWarning("Music volume applies for this session only: profile is read-only.", this);
            else saves.UpdateSettings(s => s.musicVolume = audioService.MusicVolume, true);
            changed = false;
        }
    }
    private void OnDestroy() => slider?.onValueChanged.RemoveListener(HandleSliderValueChanged);
}

using UnityEngine;
using UnityEngine.UI;
using Zenject;

public class EndGame : MonoBehaviour
{
    [SerializeField] Text Points;
    [SerializeField] Text Bonuses;

    [SerializeField] private TMPro.TMP_Text fragmentRewardsText;
    [InjectOptional] private ContentCatalogService contentCatalog;
    [SerializeField] private CosmeticRewardView cosmeticRewardsView;
    private WaveManager waveManager;
    private LevelCompletionResult result;
    private Text title;
    private string titlePrefix, pointsPrefix, bonusesPrefix;
    private bool labelsCaptured;

    [Inject]
    private void Construct(WaveManager manager)
    {
        waveManager = manager;
        if (isActiveAndEnabled) PresentResult();
    }

    private void OnEnable()
    {
        UnityEngine.Localization.Settings.LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
        PresentResult();
    }
    private void Start() => PresentResult();
    private void OnDisable()
    {
        UnityEngine.Localization.Settings.LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
        Unsubscribe();
    }
    private void OnLocaleChanged(UnityEngine.Localization.Locale _) => PresentResult();

    private void PresentResult()
    {
        var current = waveManager != null ? waveManager.CompletionResult : null;
        if (current == null) return;
        if (!labelsCaptured)
        {
            title = GetComponent<Text>();
            titlePrefix = title != null ? title.text : string.Empty;
            pointsPrefix = Points != null ? Points.text : string.Empty;
            bonusesPrefix = Bonuses != null ? Bonuses.text : string.Empty;
            labelsCaptured = true;
        }
        if (!ReferenceEquals(result, current))
        {
            Unsubscribe();
            result = current;
            result.PersistenceStatusChanged += RefreshPersistenceStatus;
        }
        if (Points != null) Points.text = $"{pointsPrefix}{result.Points} / {result.MaxPoints}";
        if (Bonuses != null) Bonuses.text = $"{bonusesPrefix}{result.Bonuses} / {result.MaxBonuses}";
        if (fragmentRewardsText != null)
        {
            if (contentCatalog == null && ProjectContext.Instance != null
                && ProjectContext.Instance.Container.HasBinding<ContentCatalogService>())
                contentCatalog = ProjectContext.Instance.Container.Resolve<ContentCatalogService>();
            fragmentRewardsText.text = FragmentRewardText.Describe(result.FragmentRewards, contentCatalog);
        }
        RefreshPersistenceStatus(result.PersistenceStatus);
    }

    private void RefreshPersistenceStatus(SavePersistenceStatus status)
    {
        if (result == null) return;
        if (cosmeticRewardsView != null) cosmeticRewardsView.Present(result.CosmeticRewards, status);
        if (title == null) return;
        string notice = status switch
        {
            SavePersistenceStatus.PendingRetry => "\nРезультат в памяти. Сохранение ожидает повторной записи.",
            SavePersistenceStatus.ReadOnly => result.RewardsApplied
                ? "\nЗапись недоступна. Результат не сохранён."
                : "\nЗапись недоступна. Награды и прохождение не начислены.",
            _ => string.Empty
        };
        title.text = $"{titlePrefix}{result.LevelIndex}{notice}";
    }

    private void Unsubscribe()
    {
        if (result == null) return;
        result.PersistenceStatusChanged -= RefreshPersistenceStatus;
        result = null;
    }
}

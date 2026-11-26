using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Zenject;

public sealed class RunRecoveryWindow : MonoBehaviour
{
    [SerializeField] private GameObject root;
    [SerializeField] private TMP_Text description, status, title, continueLabel, abandonLabel, rewardInfo;
    [SerializeField] private LocalizedString caption, continueCaption, abandonCaption, rewardCaption;
    [SerializeField] private Button continueButton, abandonButton;
    [SerializeField] private Button dismissButton;
    [SerializeField] private TMP_Text dismissLabel;
    [SerializeField] private LocalizedString dismissCaption;
    [SerializeField] private NewMainMenuTabsController tabsController;
    [SerializeField] private Button openButton;
    [SerializeField] private TMP_Text openLabel;
    private bool dismissed, mapVisible = true;
    [SerializeField] private LocalizedString[] descriptions;
    [SerializeField] private LocalizedString infiniteDescription = new("UI", "runRecovery.infiniteDescription");
    [SerializeField] private LocalizedString invalid, pending, readOnly, empty;
    private WaveCheckpointService checkpoints;
    private LocalizedString boundDescription, boundStatus;
    private bool started, loading, titleReady, continueReady, abandonReady;

    [Inject] private void Construct(WaveCheckpointService service)
    { checkpoints = service; if (started) Subscribe(); }

    private void Start()
    {
        started = true;
        // Main menu intentionally has no SceneContext, as with its other controllers.
        if (checkpoints == null)
        {
            var context = ProjectContext.Instance;
            if (context != null && context.Container.HasBinding<WaveCheckpointService>())
                checkpoints = context.Container.Resolve<WaveCheckpointService>();
        }
        if (tabsController != null)
        {
            mapVisible = tabsController.IsMapOpen;
            tabsController.MapVisibilityChanged += SetMapVisible;
        }
        if (openButton != null) openButton.onClick.AddListener(Show);
        dismissCaption.StringChanged += SetDismiss;
        if (dismissButton != null) dismissButton.onClick.AddListener(Dismiss);
        rewardCaption.StringChanged += SetRewardInfo; caption.StringChanged += SetTitle; continueCaption.StringChanged += SetContinue; abandonCaption.StringChanged += SetAbandon;
        continueButton.onClick.AddListener(Continue);
        abandonButton.onClick.AddListener(Abandon);
        Subscribe();
    }
    private void Subscribe()
    {
        if (checkpoints == null) return;
        checkpoints.RecoveryRequested -= Show;
        checkpoints.Changed -= Refresh;
        checkpoints.RecoveryRequested += Show;
        checkpoints.Changed += Refresh;
        checkpoints.PersistenceStatusChanged -= PersistenceChanged;
        checkpoints.PersistenceStatusChanged += PersistenceChanged;
        Refresh();
    }
    private void PersistenceChanged(SavePersistenceStatus _) => Refresh();
    private void Refresh()
    {
        if (checkpoints == null || loading) return;
        bool hasRun = checkpoints.HasUnfinishedRun || checkpoints.IsAbandonPending;
        root.SetActive(hasRun && mapVisible && !dismissed);
        if (openButton != null) openButton.gameObject.SetActive(hasRun && mapVisible && dismissed);
        if (!hasRun) return;
        var checkpoint = checkpoints.Read();
        bool blocked = checkpoints.PersistenceStatus == SavePersistenceStatus.ReadOnly;
        RefreshButtons();
        if (boundDescription != null) boundDescription.StringChanged -= SetDescription;
        boundDescription = checkpoint?.mode == BattleMode.Infinite ? infiniteDescription
            : checkpoint != null ? descriptions[(int)checkpoint.difficulty] : invalid;
        if (checkpoint != null) boundDescription.Arguments = checkpoint.mode == BattleMode.Infinite
            ? new object[] { checkpoint.infinite.currentLevelIndex, Mathf.Min(checkpoint.waveIndex + 1, checkpoint.infinite.level.waves.Count) }
            : new object[] { checkpoint.levelId, checkpoint.waveIndex + 1 };
        boundDescription.StringChanged += SetDescription;
        if (boundStatus != null) boundStatus.StringChanged -= SetStatus;
        boundStatus = blocked ? readOnly : checkpoints.PersistenceStatus == SavePersistenceStatus.PendingRetry ? pending : empty;
        boundStatus.StringChanged += SetStatus;
    }
    private void RefreshButtons()
    {
        bool ready = checkpoints != null && !loading && titleReady && continueReady && abandonReady
            && checkpoints.PersistenceStatus != SavePersistenceStatus.ReadOnly;
        continueButton.interactable = ready && !checkpoints.IsAbandonPending && checkpoints.Read() != null;
        abandonButton.interactable = ready && !checkpoints.IsResumePending;
    }
    private void SetMapVisible(bool visible)
    {
        if (visible && !mapVisible) dismissed = false;
        mapVisible = visible;
        if (started) Refresh();
    }
    private void Show() { dismissed = false; Refresh(); }
    private void Dismiss() { dismissed = true; Refresh(); }
    private void SetDismiss(string text) { if (dismissLabel != null) dismissLabel.text = text; }
    private void SetRewardInfo(string text) { if (rewardInfo != null) rewardInfo.text = text; }
    private void SetTitle(string text) { titleReady = !string.IsNullOrEmpty(text); if (title != null) title.text = text; RefreshButtons(); }
    private void SetContinue(string text) { if (openLabel != null) openLabel.text = text; continueReady = !string.IsNullOrEmpty(text); if (continueLabel != null) continueLabel.text = text; RefreshButtons(); }
    private void SetAbandon(string text) { abandonReady = !string.IsNullOrEmpty(text); if (abandonLabel != null) abandonLabel.text = text; RefreshButtons(); }
    private void SetDescription(string text) { if (description != null) description.text = text; }
    private void SetStatus(string text) { if (status != null) status.text = text; }
    private void Continue()
    {
        if (loading || !checkpoints.TryPrepareContinue()) { Refresh(); return; }
        loading = true;
        continueButton.interactable = abandonButton.interactable = false;
        Time.timeScale = 1f;
        try { SceneManager.LoadScene(LevelLoader.FightingSceneName); }
        catch (System.Exception error) when (error is UnityException || error is System.ArgumentException)
        {
            Debug.LogWarning("Cannot load checkpoint scene: " + error.Message);
            checkpoints.MarkRestoreFailed(); checkpoints.EndBattle(); loading = false; Refresh();
        }
    }
    private void Abandon() { if (!loading) checkpoints.Abandon(); }
    private void OnDestroy()
    {
        if (tabsController != null) tabsController.MapVisibilityChanged -= SetMapVisible;
        if (openButton != null) openButton.onClick.RemoveListener(Show);
        dismissCaption.StringChanged -= SetDismiss;
        if (dismissButton != null) dismissButton.onClick.RemoveListener(Dismiss);
        rewardCaption.StringChanged -= SetRewardInfo; caption.StringChanged -= SetTitle; continueCaption.StringChanged -= SetContinue; abandonCaption.StringChanged -= SetAbandon;
        if (checkpoints != null)
        {
            checkpoints.RecoveryRequested -= Show;
            checkpoints.Changed -= Refresh;
            checkpoints.PersistenceStatusChanged -= PersistenceChanged;
        }
        if (boundDescription != null) boundDescription.StringChanged -= SetDescription;
        if (boundStatus != null) boundStatus.StringChanged -= SetStatus;
        if (continueButton != null) continueButton.onClick.RemoveListener(Continue);
        if (abandonButton != null) abandonButton.onClick.RemoveListener(Abandon);
    }
}

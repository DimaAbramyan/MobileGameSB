using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Zenject;

public sealed class InfiniteModeLauncher : MonoBehaviour
{
    [SerializeField] private Button button;
    [SerializeField] private NewMainMenuTabsController tabsController;
    [SerializeField, Min(0)] private int recoveryMapTabIndex = 1;
    [InjectOptional] private InfiniteRunService infinite;
    [InjectOptional] private BattleLaunchService battleLaunch;
    [InjectOptional] private WaveCheckpointService checkpoints;
    [SerializeField] private InfinitePreparationPanel preparation;
    [InjectOptional] private InfiniteEntryService entry;
    private bool loading;
    public InfiniteModeConfig Configuration { get { ResolveProjectDependencies(); return infinite?.Configuration; } }
    public bool IsLoading => loading;

    private void Awake()
    {
        if (button != null) button.onClick.AddListener(StartInfinite);
        else Debug.LogError("Assign the existing Infinite Button to InfiniteModeLauncher.", this);
    }
    private void OnDestroy() { if (button != null) button.onClick.RemoveListener(StartInfinite); }

    public bool TryPrepareRun(int seed, out string reason)
        => TryPrepareRun(seed, Configuration?.difficulty, out reason);
    public bool TryPrepareRun(int seed, InfiniteDifficultyProfile profile, out string reason)
    {
        ResolveProjectDependencies();
        if (infinite == null)
        { reason = "InfiniteRunService is not bound. Assign InfiniteModeConfig in ProjectContext/ProjectManagerInstaller."; return false; }
        if (battleLaunch == null || checkpoints == null)
        { reason = "BattleLaunchService or WaveCheckpointService is not bound in ProjectContext."; return false; }
        if (!battleLaunch.TryPrepareBattle(out reason))
        {
            if (checkpoints != null && checkpoints.HasUnfinishedRun)
            { tabsController?.NavigateToTab(recoveryMapTabIndex); checkpoints.RequestRecovery(); }
            return false;
        }
        return infinite.TryStartNew(seed, profile, out reason);
    }

    private void ResolveProjectDependencies()
    {
        if (infinite != null && battleLaunch != null && checkpoints != null) return;
        // NewMainMenu also resolves Classic launch services from ProjectContext:
        // its hierarchy is not automatically injected as a battle SceneContext.
        var project = ProjectContext.Instance;
        if (project == null) return;
        var container = project.Container;
        if (infinite == null && container.HasBinding<InfiniteRunService>())
            infinite = container.Resolve<InfiniteRunService>();
        if (battleLaunch == null && container.HasBinding<BattleLaunchService>())
            battleLaunch = container.Resolve<BattleLaunchService>();
        if (entry == null && container.HasBinding<InfiniteEntryService>())
            entry = container.Resolve<InfiniteEntryService>();
        if (checkpoints == null && container.HasBinding<WaveCheckpointService>())
            checkpoints = container.Resolve<WaveCheckpointService>();
    }

    // Existing menu button opens preparation; it never charges or loads Fighting.
    public void StartInfinite()
    {
        if (loading) return;
        ResolveProjectDependencies();
        if (checkpoints != null && (checkpoints.HasUnfinishedRun || checkpoints.IsAbandonPending || checkpoints.IsResumePending))
        { tabsController?.NavigateToTab(recoveryMapTabIndex); checkpoints.RequestRecovery(); return; }
        if (preparation == null || tabsController == null)
        { Debug.LogError("Assign Infinite preparation panel and menu navigation.", this); return; }
        if (entry != null && entry.HasPendingEntry && !entry.RefundPending()) return;
        preparation.Open(this, tabsController);
    }

    public bool StartPrepared(InfiniteDifficultyProfile profile, out string reason)
    {
        reason = "infinite.error.busy";
        if (loading) return false;
        loading = true;
        if (!Application.CanStreamedLevelBeLoaded(LevelLoader.FightingSceneName))
        { loading = false; reason = "infinite.error.scene"; return false; }
        if (!TryPrepareRun(BitConverter.ToInt32(Guid.NewGuid().ToByteArray(), 0), profile, out reason))
        { loading = false; return false; }
        if (entry == null && ProjectContext.HasInstance && ProjectContext.Instance.Container.HasBinding<InfiniteEntryService>())
            entry = ProjectContext.Instance.Container.Resolve<InfiniteEntryService>();
        if (entry == null || !entry.TryReserve(infinite.Current, profile, out reason))
        { loading = false; reason ??= "infinite.error.save"; return false; }
        Time.timeScale = 1;
        try { SceneManager.LoadScene(LevelLoader.FightingSceneName); reason = null; return true; }
        catch (Exception error) when (error is UnityException || error is ArgumentException)
        {
            entry.RefundPending(); loading = false; reason = "infinite.error.scene";
            Debug.LogWarning("Cannot load Infinite battle: " + error.Message, this); return false;
        }
    }
}

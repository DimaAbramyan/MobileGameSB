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
    private InfiniteMapRouteView openingMap;
    private InfiniteRunState openingRoute;
    private InfiniteDifficultyProfile openingProfile;
    public InfiniteModeConfig Configuration { get { ResolveProjectDependencies(); return infinite?.Configuration; } }
    public bool IsLoading => loading;

    private void Awake()
    {
        if (button != null) button.onClick.AddListener(StartInfinite);
        else Debug.LogError("Assign the existing Infinite Button to InfiniteModeLauncher.", this);
    }
    private void OnDestroy()
    {
        if (button != null) button.onClick.RemoveListener(StartInfinite);
        openingMap?.Dispose();
    }

    public bool TryPrepareRun(int seed, out string reason)
        => TryPrepareRun(seed, Configuration?.difficulty, out reason);
    public bool TryPrepareRun(int seed, InfiniteDifficultyProfile profile, out string reason)
        => TryPrepareTeam(out reason) && infinite.TryStartNew(seed, profile, out reason);

    private bool TryPrepareTeam(out string reason)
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
        return true;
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
        if (openingMap != null)
        {
            tabsController.OpenAdditionalWindowOnTab(openingMap.Window.transform.parent.gameObject, recoveryMapTabIndex);
            return;
        }
        ResolveProjectDependencies();
        if (checkpoints != null && (checkpoints.HasUnfinishedRun || checkpoints.IsAbandonPending || checkpoints.IsResumePending))
        { tabsController?.NavigateToTab(recoveryMapTabIndex); checkpoints.RequestRecovery(); return; }
        if (preparation == null || tabsController == null)
        { Debug.LogError("Assign Infinite preparation panel and menu navigation.", this); return; }
        if (entry != null && entry.HasPendingEntry && !entry.RefundPending()) return;
        preparation.Open(this, tabsController);
    }

    public bool StartPrepared(InfiniteDifficultyProfile profile, out string reason, int? requestedSeed = null)
    {
        reason = "infinite.error.busy";
        if (loading || openingMap != null) return false;
        if (!Application.CanStreamedLevelBeLoaded(LevelLoader.FightingSceneName))
        { reason = "infinite.error.scene"; return false; }
        if (!TryPrepareTeam(out reason)) return false;
        if (entry == null && ProjectContext.HasInstance && ProjectContext.Instance.Container.HasBinding<InfiniteEntryService>())
            entry = ProjectContext.Instance.Container.Resolve<InfiniteEntryService>();
        if (entry == null || tabsController == null)
        { reason = "infinite.error.save"; return false; }
        if (!entry.CanReserve(profile, out reason)) return false;

        int seed = requestedSeed ?? BitConverter.ToInt32(Guid.NewGuid().ToByteArray(), 0);
        if (!infinite.TryPrepareOpeningRoute(seed, profile, out var route, out reason)) return false;
        if (route.sector == null)
        { reason = "Infinite has no sector configuration."; return false; }

        var mapTab = tabsController.GetTabWindow(recoveryMapTabIndex);
        var infinitePanel = mapTab != null ? mapTab.transform.Find("Infinite") as RectTransform : null;
        if (infinitePanel == null)
        { reason = "Assign the Infinite panel under the Maps tab."; return false; }

        openingRoute = route;
        openingProfile = profile;
        tabsController.OpenAdditionalWindowOnTab(infinitePanel.gameObject, recoveryMapTabIndex);
        openingMap = new InfiniteMapRouteView(infinitePanel, route.sector,
            infinite.Configuration.routeStyle, previewOffRoute: false, embedded: true);
        openingMap.SetOpeningActions(StartFromRouteNode, CloseOpeningMap);
        return true;
    }

    private void StartFromRouteNode(int nodeId)
    {
        if (loading || openingMap == null) return;
        loading = true;
        openingMap.Refresh(null, false);
        if (TryPrepareTeam(out string reason)
            && infinite.TryPlanOpeningBattle(openingRoute, nodeId, out var run, out reason)
            && entry.TryReserve(run, openingProfile, out reason))
        {
            infinite.ActivateOpeningBattle(run);
            Time.timeScale = 1f;
            try { SceneManager.LoadScene(LevelLoader.FightingSceneName); return; }
            catch (Exception error) when (error is UnityException || error is ArgumentException)
            {
                entry.RefundPending();
                infinite.Finish(true);
                reason = "infinite.error.scene";
                Debug.LogWarning("Cannot load Infinite battle: " + error.Message, this);
            }
        }

        loading = false;
        openingMap.Refresh(reason?.StartsWith("infinite.", StringComparison.Ordinal) == true
            || reason?.StartsWith("runRecovery.", StringComparison.Ordinal) == true
            ? InfinitePreparationPanel.Text(reason) : reason, true);
    }

    private void CloseOpeningMap()
    {
        if (loading || openingMap == null) return;
        tabsController.GoToPreviousWindow();
        openingMap.Dispose();
        openingMap = null;
        openingRoute = null;
        openingProfile = null;
    }
}

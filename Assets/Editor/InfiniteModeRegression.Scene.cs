using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Game.Infrastructure.Analytics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.UnityConsent;
using Zenject;
using Object = UnityEngine.Object;

public static partial class InfiniteModeRegression
{
    sealed class OfflineInfiniteBackend : IUnityAnalyticsBackend
    {
        public ConsentStatus Consent => ConsentStatus.Denied;
        public event Action<ConsentStatus> ConsentChanged { add { } remove { } }
        public Task InitializeAsync(string environmentName) => Task.CompletedTask;
        public void SetConsent(bool granted) { }
        public void RecordEvent(Unity.Services.Analytics.Event value) { }
        public void Dispose() { }
    }
    static string FileHash(string path)
    {
        if (!File.Exists(path)) return null;
        using var sha = SHA256.Create();
        return Convert.ToBase64String(sha.ComputeHash(File.ReadAllBytes(path)));
    }
    public static IEnumerator PlayConfiguredButtonAndActualScene() => PlayConfiguredScene(false);
    public static IEnumerator PlayConfiguredRunBuffsAndActualScene() => PlayConfiguredScene(true);
    private static IEnumerator PlayConfiguredScene(bool exerciseBuffs)
    {
        Check(Application.isPlaying && !ProjectContext.HasInstance, "Run this scene probe in a fresh isolated PlayMode test session");
        using var f = new Fixture();
        string userProfile = Path.Combine(Application.persistentDataPath, "Saves", "Profile", "player.json");
        string originalProfile = FileHash(userProfile);
        string originalSelection = PlayerPrefs.GetString("MainMenuSelectedShips", string.Empty);
        var originalRandom = UnityEngine.Random.state;
        float oldScale = Time.timeScale;
        ProjectContext project = null; WaveManager manager = null; Scene battle = default;
        Action install = () =>
        {
            var container = ProjectContext.Instance.Container;
            container.Rebind<SaveManager>().FromInstance(f.saves).AsCached();
            container.Rebind<IUnityAnalyticsBackend>().FromInstance(new OfflineInfiniteBackend()).AsCached();
        };
        ProjectContext.PostInstall += install;
        try
        {
            f.saves.UpdateOnboarding(o => { o.hasLaunched = true; o.tutorialStatus = TutorialStatus.Skipped; });
            f.saves.UpdateProgression(p => p.resources.metal = 1000, true);
            project = ProjectContext.Instance;
            Check(project.Container.Resolve<SaveManager>().ProfilePath.StartsWith(f.root, StringComparison.OrdinalIgnoreCase), "Live scene did not receive temporary save root");
            var selection = project.Container.Resolve<TeamSelectionService>();
            var hull = AssetDatabase.LoadAssetAtPath<HullContentDefinition>("Assets/GameContent/Hulls/Data/ArcanoidContent.asset");
            var gun = AssetDatabase.LoadAssetAtPath<WeaponContentDefinition>("Assets/GameContent/Weapons/Data/MiniGunContent.asset");
            var selected = new SaveShip[2];
            for (int i = 0; i < 2; i++)
            {
                var body = exerciseBuffs && i == 1
                    ? AssetDatabase.LoadAssetAtPath<HullContentDefinition>("Assets/GameContent/Hulls/Data/GhostContent.asset") : hull;
                selected[i] = new SaveShip(body.Data.shipId,
                    new[] { new WeaponDataSer(0, Vector3.zero, gun.Data.EnergyCost, gun.Id, true) }, "Infinite scene fixture " + i, "")
                    { hullContentId = body.Id, colors = body.DefaultColorPalette };
            }
            var memory = Field<object>(selection, "state");
            Set(memory, "ships", selected); Set(memory, "shipNames", selected.Select(s => s.shipName).ToArray());
            // Runtime menu copy uses the temporary ProjectContext bindings; original editor scene stays untouched.
            SceneManager.LoadScene(LevelLoader.MainMenuSceneName);
            yield return null;
            var button = Object.FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Single(b => b.name == "Infinite" && b.gameObject.scene.path == "Assets/Scenes/NewMainMenu.unity");
            Check(button.GetComponent<InfiniteModeLauncher>() != null, "Saved main-menu Infinite button is not wired");
            string progressBefore = JsonUtility.ToJson(f.saves.ReadSnapshot().progression.levels);
            button.onClick.Invoke();
            yield return null;
            var panel = Object.FindFirstObjectByType<InfinitePreparationPanel>();
            Check(panel != null && panel.DisplayedCost == "250" && panel.SelectedProfile.entryMetalCost == 250,
                "Infinite button must open preparation with Hard, not start a battle");
            Check(Object.FindFirstObjectByType<WaveManager>() == null && f.saves.ReadProgression().resources.metal == 1000,
                "Opening preparation started or charged a run");
            var canvas = panel.GetComponentInParent<Canvas>();
            Check(canvas.transform.Find("Resuorses").gameObject.activeInHierarchy && canvas.transform.Find("BottomButtons").gameObject.activeInHierarchy,
                "Persistent bars were hidden");
            panel.SelectDifficulty(0); Check(panel.DisplayedCost == "100", "Normal price did not update");
            panel.SelectDifficulty(2); Check(panel.DisplayedCost == "500", "Nightmare price did not update");
            panel.Close(); Check(!panel.gameObject.activeInHierarchy && f.saves.ReadProgression().resources.metal == 1000,"Back charged or failed to close");
            button.onClick.Invoke();
            canvas.transform.Find("BottomButtons/Map").GetComponent<Button>().onClick.Invoke();
            Check(!panel.gameObject.activeInHierarchy,"Bottom navigation failed to close preparation");
            canvas.transform.Find("BottomButtons/MainMenu").GetComponent<Button>().onClick.Invoke();
            button.onClick.Invoke(); panel.SelectDifficulty(1);
            yield return null;
            int expectedWidth=SessionState.GetInt("InfinitePreparation.VerifyWidth",0), expectedHeight=SessionState.GetInt("InfinitePreparation.VerifyHeight",0);
            Check(expectedWidth==0||(Screen.width==expectedWidth&&Screen.height==expectedHeight),$"Game View mismatch: {Screen.width}x{Screen.height}");
            CheckPreparationRect(panel);
            ScreenCapture.CaptureScreenshot($"AgentArtifacts/InfinitePreparation/{Screen.width}x{Screen.height}.png");
            yield return new WaitForSecondsRealtime(.25f);
            var wallet = project.Container.Resolve<PlayerResourceWallet>();
            f.saves.UpdateProgression(p => p.resources.metal=0,true); typeof(PlayerResourceWallet).GetMethod("RefreshFromPersistence", Fields).Invoke(wallet,new object[]{false});
            panel.StartSelected();
            Check(SceneManager.GetActiveScene().name == LevelLoader.MainMenuSceneName && !f.saves.ReadRunState().hasActiveRun,
                "Insufficient funds started a battle");
            f.saves.UpdateProgression(p => p.resources.metal=1000,true); typeof(PlayerResourceWallet).GetMethod("RefreshFromPersistence", Fields).Invoke(wallet,new object[]{false}); panel.SelectDifficulty(1);
            ScreenCapture.CaptureScreenshot("AgentArtifacts/InfinitePreparation/panel.png");
            yield return new WaitForSecondsRealtime(.2f); yield return null;
            panel.StartSelected();
            yield return null;
            var openingRoute = Object.FindObjectsByType<ScrollRect>(FindObjectsSortMode.None)
                .Single(scroll => scroll.name == "Route viewport" && scroll.gameObject.scene == panel.gameObject.scene);
            Check(Object.FindFirstObjectByType<WaveManager>() == null && f.saves.ReadProgression().resources.metal == 1000,
                "Confirming difficulty started or charged a battle before choosing a node");
            var routeTransform = openingRoute.transform.parent.parent;
            var infinitePanel = canvas.transform.Find("ScreenRoot/Maps/Infinite");
            Check(infinitePanel != null && routeTransform.parent == infinitePanel && openingRoute.isActiveAndEnabled,
                "The route is outside the existing Infinite panel");
            var openingNodes = openingRoute.content.GetComponentsInChildren<Button>();
            var initialNode = openingNodes.Single(node => node.interactable);
            Check(openingRoute.vertical && !openingRoute.horizontal && openingRoute.inertia
                && openingRoute.movementType == ScrollRect.MovementType.Elastic
                && openingRoute.content.rect.height > openingRoute.viewport.rect.height
                && openingRoute.verticalNormalizedPosition < .01f
                && ((RectTransform)openingNodes[^1].transform).anchoredPosition.y > ((RectTransform)initialNode.transform).anchoredPosition.y,
                "The map should open at the bottom and scroll toward higher layers");
            float bottom = openingRoute.content.anchoredPosition.y;
            openingRoute.verticalNormalizedPosition = 1f;
            Check(openingRoute.content.anchoredPosition.y < bottom, "Scrolling could not reveal the upper layers");
            openingRoute.verticalNormalizedPosition = 0f;
            initialNode.onClick.Invoke();
            for (float deadline = Time.realtimeSinceStartup + 15f; Time.realtimeSinceStartup < deadline;)
            {
                manager = Object.FindFirstObjectByType<WaveManager>();
                if (manager != null)
                {
                    var popup = Field<WaveProgressPopup>(manager, "waveProgressPopup");
                    if (popup != null) Set(popup, "visibleDuration", 0f);
                }
                if (manager != null && manager.InfiniteState != null && Field<bool>(manager, "infiniteWaveActive")) break;
                if (manager != null) ResumeFixturePause(manager);
                yield return null;
            }
            Check(manager != null && manager.IsInfinite && Field<bool>(manager, "infiniteWaveActive"), "Configured button failed to start the actual Fighting scene: " + InfiniteDiagnostic(manager));
            battle = manager.gameObject.scene;
            Check(f.saves.ReadProgression().resources.metal == 750 && f.saves.ReadSnapshot().infiniteEntry?.pending != true,
                "Entry did not charge once or was not committed with the first checkpoint");
            Check(manager.InfiniteState.difficulty.profileId == project.Container.Resolve<InfiniteModeConfig>().difficulty.id, "Selected Hard profile did not reach battle");
            var player = Field<PlayerController>(manager, "playerController");
            var ship = player.CurrentShip;
            Check(ship != null && project.Container.Resolve<TeamSave>().AllSavesThatLoaded.Length == 2, "Actual scene lost the chosen team");
            RunBuffManager buffs = null;
            string buffPayload = null;
            var actualTeam = player.GetComponentsInChildren<ParentShip>(true).Where(player.IsTeamShip).OrderBy(s => s.RunSlot).ToArray();
            if (exerciseBuffs)
            {
                buffs = project.Container.Resolve<RunBuffManager>();
                Check(actualTeam.Length == 2, "Actual Run Buff team is missing");
                float totalShield = actualTeam.Sum(s => s.MaximumShieldPoints);
                float totalHull = actualTeam.Sum(s => s.MaximumHealthPoints);
                float[] radii = actualTeam.Select(s => s.GetComponentInChildren<Magnite>(true).MagnetRadius).ToArray();
                float[] cooldowns = actualTeam.Select(s => s.ActiveAbility.CooldownDuration).ToArray();
                float[] intervals = actualTeam.Select(s => { var w = s.GetComponent<WeaponController>(); return w.GetEffectiveReloadMultiplier(w.weapons[0]); }).ToArray();
                foreach (var definition in buffs.GetAvailableBuffs())
                    for (int i = 0; i < 2; i++) Check(buffs.TryGrant(definition.Id, out string reason), reason);
                Check(buffs.GetActiveBuffs().Count == 11, "Actual scene catalog is not eleven buffs");
                for (int i = 0; i < actualTeam.Length; i++)
                {
                    Near(actualTeam[i].ActiveAbility.CooldownDuration, cooldowns[i] / 1.05f, "Actual hull ability was not injected with Run Buffs");
                    var weapons = actualTeam[i].GetComponent<WeaponController>();
                    Near(weapons.GetEffectiveReloadMultiplier(weapons.weapons[0]), intervals[i] / 1.08f, "Actual mounted weapon ignored Run Fire Rate");
                    Near(actualTeam[i].GetRunOutgoingDamageMultiplier(EnemyDamageType.Kinetick), 1.10f, "Actual kinetic damage modifier");
                    Near(actualTeam[i].GetRunOutgoingDamageMultiplier(EnemyDamageType.Plazma), 1.10f, "Actual plasma damage modifier");
                    Near(actualTeam[i].RunHullRegenerationMultiplier, 1.5625f, "Actual hull regeneration modifier");
                    Near(actualTeam[i].RunShieldRegenerationMultiplier, 1.3225f, "Actual shield regeneration modifier");
                    Near(actualTeam[i].GetComponentInChildren<Magnite>(true).MagnetRadius, radii[i] * 1.16f, "Actual magnet radius modifier");
                }
                Near(actualTeam.Sum(s => s.MaximumShieldPoints), totalShield + 2f, "Actual shield projection failed");
                Near(actualTeam.Sum(s => s.MaximumHealthPoints), totalHull + 2f, "Actual hull projection failed");
                var actualWallet = project.Container.Resolve<PlayerResourceWallet>(); int metalBefore = actualWallet.Metal;
                for (int i = 0; i < 10; i++)
                {
                    var metal = f.Go("Actual injected Run Buff metal pickup").AddComponent<MetalPickup>();
                    project.Container.Inject(metal);
                    Check(metal.TryCollect(actualTeam[i % 2]), "Actual injected pickup failed");
                }
                Check(actualWallet.Metal == metalBefore + 12, "Actual wallet did not receive the pickup multiplier");
                buffPayload = JsonUtility.ToJson(manager.InfiniteState.runBuffs);
            }
            foreach (var body in Object.FindObjectsByType<ParentShip>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                Set(body, "damageInvulnerableUntil", Time.time + 1000);
                var weapons = body.GetComponent<WeaponController>();
                if (weapons != null) Set(weapons, "shootingSuppressionRequests", 1);
                foreach (var regen in body.GetComponents<HealthRegeneration>()) regen.enabled = false;
                foreach (var regen in body.GetComponents<ShieldRegeneration>()) regen.enabled = false;
            }
            float health = ship.MaximumHealthPoints * .6f, shield = ship.MaximumShieldPoints * .25f;
            ship.SetHealthPoints(health); ship.SetShieldPoints(shield);
            int boundaries = 0; bool preserved = true;
            var run = project.Container.Resolve<InfiniteRunService>();
            run.BetweenLevelsEntered += () => { boundaries++; preserved &= ship.CurrentHealthPoints == health && ship.CurrentShieldPoints == shield; };
            for (float deadline = Time.realtimeSinceStartup + 30f; Time.realtimeSinceStartup < deadline && run.Current.currentLevelIndex < 3 && !manager.IsBattleFinished;)
            {
                ResumeFixturePause(manager);
                if (Field<bool>(manager, "infiniteWaveActive")) { manager.CompleteCurrentWave(); manager.CompleteCurrentWave(); }
                var route = manager.transform.Find("Infinite sector route");
                if (route != null)
                {
                    var view = route.GetComponentInChildren<InfiniteEventView>();
                    if (view != null)
                    {
                        var eventButtons = view.GetComponentsInChildren<Button>();
                        if (eventButtons.Length > 0 && eventButtons[^1].interactable) eventButtons[^1].onClick.Invoke();
                    }
                    else
                    {
                        var options = route.GetComponentsInChildren<Button>();
                        int next = Array.FindIndex(run.Current.sector.nodes, node => node.state == InfiniteMapNodeState.Available
                            && node.anomalyPlan?.HasAnomalies != true && node.type == InfiniteMapNodeType.Battle);
                        if (next < 0) next = Array.FindIndex(run.Current.sector.nodes, node => node.state == InfiniteMapNodeState.Available);
                        if ((uint)next < (uint)options.Length) options[next].onClick.Invoke();
                    }
                }
                yield return null;
            }
            Check(run.Current.currentLevelIndex == 3 && boundaries == 2 && preserved, "Two actual-scene level transitions failed or restored full HP/Shield: " + InfiniteDiagnostic(manager));
            Check(manager.CompletionResult == null && JsonUtility.ToJson(f.saves.ReadSnapshot().progression.levels) == progressBefore, "Actual Infinite scene awarded Classic progress");
            Check(project.Container.Resolve<WaveCheckpointService>().Read()?.infinite.currentLevelIndex == 3, "Actual scene did not checkpoint the next level");
            if (exerciseBuffs)
            {
                Check(JsonUtility.ToJson(run.Current.runBuffs) == buffPayload, "Actual stage transitions lost buffs");
                var checkpoint = project.Container.Resolve<WaveCheckpointService>();
                Check(JsonUtility.ToJson(checkpoint.Read().infinite.runBuffs) == buffPayload, "Actual Wave Checkpoint omitted buffs");
                actualTeam[0].Dying(); actualTeam[1].Dying();
                Check(!manager.IsBattleFinished && buffs.RevivalCharges == 1
                    && actualTeam.All(s => !s.IsDestroyed && s.CurrentHealthPoints == 1f), "Actual team revival failed");
                var previous = player.CurrentShip; player.GetComponent<ShipSelect>().SwitchShip();
                Check(player.CurrentShip != previous && !player.ControlsLocked, "Actual revived hull cannot be controlled/switched");
                Check((bool)typeof(WaveManager).GetMethod("CaptureCheckpoint", Fields).Invoke(manager, null), "Actual revival checkpoint failed");
                Check(checkpoint.Read().infinite.runBuffs.buffs.Single(b => b.id == "second-chance").remainingRevives == 1,
                    "Actual checkpoint restored spent charge");
            }
            else File.WriteAllText("AgentArtifacts/Infinite/live-scene-probe.json", "{\"passed\":true,\"reachedLevel\":3,\"boundaries\":2,\"temporaryProfile\":true,\"actualMainMenuButton\":true,\"realFightingScene\":true,\"clearSignalsScripted\":true}");
            Check(manager.AbandonInfiniteBattle(), "Actual scene voluntary exit failed");
        }
        finally
        {
            ProjectContext.PostInstall -= install;
            if (manager != null && !manager.IsBattleFinished) manager.AbandonInfiniteBattle();
            if (!battle.IsValid() && manager != null) battle = manager.gameObject.scene;
            if (!battle.IsValid() && (SceneManager.GetActiveScene().path == "Assets/Scenes/NewMainMenu.unity"
                || SceneManager.GetActiveScene().path == "Assets/Scenes/Fighting.unity")) battle = SceneManager.GetActiveScene();
            if (battle.IsValid() && battle.isLoaded)
            {
                foreach (var root in battle.GetRootGameObjects()) if (root != null) Object.DestroyImmediate(root);
                var empty = SceneManager.CreateScene("Infinite scene probe cleanup"); SceneManager.SetActiveScene(empty);
                SceneManager.UnloadSceneAsync(battle);
            }
            if (project != null) Object.DestroyImmediate(project.gameObject);
            Time.timeScale = oldScale; UnityEngine.Random.state = originalRandom;
            Check(FileHash(userProfile) == originalProfile && PlayerPrefs.GetString("MainMenuSelectedShips", string.Empty) == originalSelection,
                "Scene probe changed real user data");
        }
    }
    static void CheckPreparationRect(InfinitePreparationPanel panel)
    {
        Canvas.ForceUpdateCanvases(); panel.GetComponent<InfinitePreparationBounds>().Apply();
        Rect Bounds(RectTransform t) { var points=new Vector3[4];t.GetWorldCorners(points);return Rect.MinMaxRect(points[0].x,points[0].y,points[2].x,points[2].y); }
        var canvas=panel.GetComponentInParent<Canvas>();var area=Bounds((RectTransform)panel.transform);
        var center=Bounds((RectTransform)canvas.transform.Find("ScreenRoot"));
        Check(Mathf.Abs(area.xMin-center.xMin)<.1f&&Mathf.Abs(area.xMax-center.xMax)<.1f,"Background does not cover the entire central width");
        var top=Bounds((RectTransform)canvas.transform.Find("Resuorses"));
        var bottom=Bounds((RectTransform)canvas.transform.Find("BottomButtons/MainMenu"));
        Check(area.yMax<=top.yMin+.05f&&area.yMin>=bottom.yMax-.05f,"Panel overlaps top/bottom bars");
        foreach(var control in panel.GetComponentsInChildren<Button>(false))
        { var r=Bounds((RectTransform)control.transform);Check(r.yMin>=area.yMin-.05f&&r.yMax<=area.yMax+.05f,"Control outside central bounds"); }
    }
    static void ResumeFixturePause(WaveManager manager)
    {
        if (manager.BattlePause == null) return;
        Set(manager.BattlePause, "applicationFocused", true); Set(manager.BattlePause, "applicationPaused", false);
        manager.BattlePause.PauseOff();
    }
}

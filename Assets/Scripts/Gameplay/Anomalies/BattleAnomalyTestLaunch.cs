#if UNITY_EDITOR
using System;
using System.IO;
using Game.Infrastructure.Analytics;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Zenject;

/// <summary>Consumes the Preview launch request before installers awaken in an isolated Play session.</summary>
public static class BattleAnomalyTestLaunch
{
    public const string WaveKey = "BattleAnomalyTest.Wave";
    public const string PlanKey = "BattleAnomalyTest.Plan";
    public const string LevelKey = "BattleAnomalyTest.Level";
    public static bool IsActive { get; private set; }
    public static GameObject WavePrefab { get; private set; }
    public static BattleAnomalyPlan Plan { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        ProjectContext.PostInstall -= Install;
        SceneManager.activeSceneChanged -= EndOnSceneExit;
        IsActive = false;
        WavePrefab = null;
        Plan = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Prepare()
    {
        string wavePath = SessionState.GetString(WaveKey, string.Empty);
        if (string.IsNullOrEmpty(wavePath)) return;
        string json = SessionState.GetString(PlanKey, string.Empty);
        string levelPath = SessionState.GetString(LevelKey, string.Empty);
        SessionState.EraseString(WaveKey);
        SessionState.EraseString(PlanKey);
        SessionState.EraseString(LevelKey);
        var wave = AssetDatabase.LoadAssetAtPath<GameObject>(wavePath);
        var level = AssetDatabase.LoadAssetAtPath<LevelConfig>(levelPath);
        var plan = JsonUtility.FromJson<BattleAnomalyPlan>(json);
        if (wave == null || level == null || plan?.IsValid() != true || ProjectContext.HasInstance)
        {
            Debug.LogError("Anomaly test could not start in an isolated Fighting scene.");
            EditorApplication.delayCall += () => EditorApplication.isPlaying = false;
            return;
        }
        IsActive = true;
        WavePrefab = wave;
        Plan = plan;
        LevelLoader.SelectLevel(level);
        ProjectContext.PostInstall += Install;
        SceneManager.activeSceneChanged += EndOnSceneExit;
    }

    private static void EndOnSceneExit(Scene previous, Scene next)
    {
        if (previous.name == LevelLoader.FightingSceneName && next.name != LevelLoader.FightingSceneName)
            EditorApplication.delayCall += () => EditorApplication.isPlaying = false;
    }

    private static void Install()
    {
        ProjectContext.PostInstall -= Install;
        var container = ProjectContext.Instance.Container;
        string root = Path.GetFullPath(Path.Combine("AgentArtifacts", "AnomalyTestProfiles", Guid.NewGuid().ToString("N")));
        var saves = new SaveManager(root);
        saves.UpdateOnboarding(onboarding => { onboarding.hasLaunched = true; onboarding.tutorialStatus = TutorialStatus.Skipped; });
        container.Rebind<SaveManager>().FromInstance(saves).AsCached();
        container.Rebind<IUnityAnalyticsBackend>().FromInstance(new OfflineBackend()).AsCached();
        var gun = AssetDatabase.LoadAssetAtPath<WeaponContentDefinition>("Assets/GameContent/Weapons/Data/MiniGunContent.asset");
        var first = AssetDatabase.LoadAssetAtPath<HullContentDefinition>("Assets/GameContent/Hulls/Data/ArcanoidContent.asset");
        var second = AssetDatabase.LoadAssetAtPath<HullContentDefinition>("Assets/GameContent/Hulls/Data/GhostContent.asset");
        container.Resolve<TeamSave>().AllSavesThatLoaded = new[] { Loadout(first, gun), Loadout(second, gun) };
    }

    private static SaveData Loadout(HullContentDefinition hull, WeaponContentDefinition gun) => new()
    {
        shipId = hull.Data.shipId,
        hullContentId = hull.Id,
        shipName = hull.name,
        colors = hull.DefaultColorPalette,
        WeaponData = new[] { new WeaponDataSer(0, Vector3.zero, gun.Data.EnergyCost, gun.Id, true) }
    };

    private sealed class OfflineBackend : IUnityAnalyticsBackend
    {
        public UnityEngine.UnityConsent.ConsentStatus Consent => UnityEngine.UnityConsent.ConsentStatus.Denied;
        public event Action<UnityEngine.UnityConsent.ConsentStatus> ConsentChanged { add { } remove { } }
        public System.Threading.Tasks.Task InitializeAsync(string environmentName) => System.Threading.Tasks.Task.CompletedTask;
        public void SetConsent(bool granted) { }
        public void RecordEvent(Unity.Services.Analytics.Event value) { }
        public void Dispose() { }
    }
}
#endif

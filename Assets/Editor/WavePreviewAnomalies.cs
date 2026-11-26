using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed partial class WaveConductorShootingPreview
{
    private void DrawAnomalyPreview()
    {
        if (Anomalies == null) return;
        if (lightSettings != null) DrawLightAbsorptionOutline();
        float z = TargetPosition.z;
        var pair = Anomalies.Portals;
        if (pair.IsActive)
        {
            using var scope = new Handles.DrawingScope(new Color(.48f, .89f, 1f, Anomalies.PortalOpacity));
            Vector3 first = new(pair.First.x, pair.First.y, z);
            Vector3 second = new(pair.Second.x, pair.Second.y, z);
            Handles.DrawWireDisc(first, Vector3.forward, pair.Radius);
            Handles.DrawWireDisc(second, Vector3.forward, pair.Radius);
            Handles.DrawDottedLine(first, second, 5f);
        }
        foreach (var cloud in Anomalies.Nebulae)
        {
            using var scope = new Handles.DrawingScope(
                cloud.warningLeft > 0f ? new Color(.75f, .65f, 1f, .55f) : new Color(.7f, .85f, 1f),
                Matrix4x4.TRS(new Vector3(cloud.position.x, cloud.position.y, z), Quaternion.identity,
                    new Vector3(cloud.halfSize.x, cloud.halfSize.y, 1f)));
            if (Anomalies.Nebula.shape == NebulaShape.Box) Handles.DrawWireCube(Vector3.zero, new Vector3(2f, 2f, 0f));
            else Handles.DrawWireDisc(Vector3.zero, Vector3.forward, 1f);
        }
        bool hasBounds = EnemyEmissionOriginSettings.TryGetGameplayBounds(WavePreviewGameplayCamera.GameplayCamera, z, out var bounds);
        foreach (var meteor in Anomalies.Meteors)
        {
            Handles.color = new Color(1f, .65f, .3f);
            bool warning = meteor.warningLeft > 0f || hasBounds && meteor.position.y - meteor.halfSize.y > bounds.yMax;
            float y = warning && hasBounds ? bounds.yMax - meteor.halfSize.y - .12f : meteor.position.y;
            var position = new Vector3(meteor.position.x, y, z);
            Handles.DrawWireDisc(position, Vector3.forward, meteor.halfSize.x);
            Handles.DrawLine(position, position + (Vector3)meteor.direction * meteor.halfSize.x);
        }
        string status = Anomalies.BlocksSwitch(TargetPosition) ? "Nebula: manual switching blocked" : null;
        if (Anomalies.ShieldsSuppressed)
            status = status == null ? "Shields suppressed" : "Shields suppressed\n" + status;
        var protection = Anomalies.ProjectileProtection;
        if (protection != null)
        {
            string damage = $"Indestructible projectiles · player projectile damage ×{protection.playerProjectileDamageMultiplier:0.##}";
            status = status == null ? damage : status + "\n" + damage;
        }
        if (status != null)
        {
            Handles.color = Color.cyan;
            Handles.Label(TargetPosition + Vector3.right * .5f, status);
        }
    }

    private void DrawLightAbsorptionOutline()
    {
        using var scope = new Handles.DrawingScope(new Color(.95f, .79f, .37f));
        Vector3 origin = TargetPosition;
        Handles.DrawWireDisc(origin, Vector3.forward, lightSettings.circleRadius);
        DrawCone(lightSettings.ConeDirection(Vector2.up, true));
        DrawCone(lightSettings.ConeDirection(Vector2.up, false));

        void DrawCone(Vector3 direction)
        {
            float halfAngle = lightSettings.coneAngle * .5f;
            float range = lightSettings.coneRange;
            Vector3 start = Quaternion.Euler(0f, 0f, -halfAngle) * direction;
            Vector3 end = Quaternion.Euler(0f, 0f, halfAngle) * direction;
            Handles.DrawWireArc(origin, Vector3.forward, start, lightSettings.coneAngle, range);
            Handles.DrawLine(origin, origin + start * range);
            Handles.DrawLine(origin, origin + end * range);
        }
    }
}

public sealed partial class WavePreviewPlayerWindow
{
    private const string CatalogPath = BattleAnomalyEditorTools.CatalogPath;
    [SerializeField] private BattleAnomalyCatalog anomalyCatalog;
    [SerializeField] private List<BattleAnomalyDefinition> selectedAnomalies = new();
    [SerializeField] private int anomalySeed = 2048;
    [SerializeField] private bool showAnomalies;
    private int anomalyRevision;
    private string anomalyResult;
    private string anomalyError;

    private BattleAnomalyPlan TryBuildAnomalyPlan()
    {
        anomalyError = null;
        try { return BattleAnomalyPlan.Create(anomalySeed, selectedAnomalies); }
        catch (ArgumentException exception) { anomalyError = exception.Message; return null; }
    }

    private int AnomalyRevision()
    {
        unchecked
        {
            int hash = anomalySeed;
            foreach (var item in selectedAnomalies)
                hash = hash * 31 + (item == null ? 0 : item.GetInstanceID() * 397 ^ EditorUtility.GetDirtyCount(item));
            return hash;
        }
    }

    private void RefreshAnomalyConfiguration()
    {
        int revision = AnomalyRevision();
        if (revision == anomalyRevision) return;
        anomalyRevision = revision;
        var plan = TryBuildAnomalyPlan();
        if (plan == null)
        {
            Release();
            return;
        }
        player.AnomalyPlan = plan;
        invalidated = true;
    }

    private void DrawAnomalyTools()
    {
        showAnomalies = EditorGUILayout.Foldout(showAnomalies, $"Battle Anomalies ({selectedAnomalies.Count})", true);
        if (!showAnomalies) return;
        if (anomalyCatalog == null)
            anomalyCatalog = AssetDatabase.LoadAssetAtPath<InfiniteModeConfig>(BattleAnomalyEditorTools.ModePath)?.anomalyCatalog
                ?? AssetDatabase.LoadAssetAtPath<BattleAnomalyCatalog>(CatalogPath);
        anomalyCatalog = (BattleAnomalyCatalog)EditorGUILayout.ObjectField("Catalog", anomalyCatalog, typeof(BattleAnomalyCatalog), false);
        anomalySeed = EditorGUILayout.IntField("Anomaly Seed", anomalySeed);
        if (anomalyCatalog != null)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Clear")) selectedAnomalies.Clear();
                if (GUILayout.Button("Load preset…"))
                {
                    var menu = new GenericMenu();
                    foreach (var preset in anomalyCatalog.testPresets)
                    {
                        if (preset == null) continue;
                        var captured = preset;
                        menu.AddItem(new GUIContent(captured.label), false, () =>
                        {
                            selectedAnomalies = new List<BattleAnomalyDefinition>(captured.definitions);
                            anomalyResult = null;
                            Repaint();
                        });
                    }
                    menu.ShowAsContext();
                }
            }
            foreach (var definition in anomalyCatalog.definitions)
            {
                if (definition == null) continue;
                using var row = new EditorGUILayout.HorizontalScope();
                bool selected = selectedAnomalies.Contains(definition);
                bool toggled = EditorGUILayout.ToggleLeft(new GUIContent(definition.name, definition.englishDescription), selected);
                if (toggled != selected)
                {
                    if (toggled) selectedAnomalies.Add(definition);
                    else selectedAnomalies.Remove(definition);
                    anomalyResult = null;
                }
                if (GUILayout.Button("Settings", GUILayout.Width(75))) Selection.activeObject = definition;
            }
        }
        else EditorGUILayout.HelpBox("Assign the sample catalog from Assets/Config/Infinite/Anomalies.", MessageType.Info);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Play Test Battle"))
                RunAnomalyAction(plan => BattleAnomalyEditorTools.StartBattle(source, plan));
            if (GUILayout.Button("Check Replay / Measure"))
                RunAnomalyAction(plan =>
                {
                    anomalyResult = BattleAnomalyEditorTools.Measure(source, targetPosition, plan);
                    UnityEngine.Debug.Log(anomalyResult, source);
                });
        }
        if (!string.IsNullOrEmpty(anomalyError)) EditorGUILayout.HelpBox(anomalyError, MessageType.Error);
        if (!string.IsNullOrEmpty(anomalyResult)) EditorGUILayout.HelpBox(anomalyResult, MessageType.Info);
    }

    private void RunAnomalyAction(Action<BattleAnomalyPlan> action)
    {
        var plan = TryBuildAnomalyPlan();
        if (plan == null) return;
        try { action(plan); }
        catch (Exception exception) { anomalyResult = exception.Message; }
    }
}

[InitializeOnLoad]
public static class BattleAnomalyEditorTools
{
    public const string CatalogPath = "Assets/Config/Infinite/Anomalies/Catalog.asset";
    public const string ModePath = "Assets/Config/Infinite/InfiniteMode.asset";
    private const string PriorStartKey = "BattleAnomalyTest.PriorPlayStartScene";
    private const string StartingKey = "BattleAnomalyTest.Starting";
    private const string ScenePath = "Assets/Scenes/Fighting/Fighting.unity";

    static BattleAnomalyEditorTools()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredEditMode || !SessionState.GetBool(StartingKey, false)) return;
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(
                SessionState.GetString(PriorStartKey, string.Empty));
            SessionState.EraseString(PriorStartKey);
            SessionState.EraseBool(StartingKey);
            SessionState.EraseString(BattleAnomalyTestLaunch.WaveKey);
            SessionState.EraseString(BattleAnomalyTestLaunch.PlanKey);
            SessionState.EraseString(BattleAnomalyTestLaunch.LevelKey);
        };
    }

    public static void StartBattle(Wave wave, BattleAnomalyPlan plan)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            throw new InvalidOperationException("Wait until the editor is idle in Edit Mode.");
        if (EditorSettings.enterPlayModeOptionsEnabled && EditorSettings.enterPlayModeOptions != EnterPlayModeOptions.None)
            throw new InvalidOperationException("Anomaly test uses normal domain and scene reload. Enable both in Project Settings > Editor.");
        var dirty = new List<string>();
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            var scene = SceneManager.GetSceneAt(i);
            if (scene.isDirty) dirty.Add(string.IsNullOrEmpty(scene.path) ? scene.name : scene.path);
        }
        var stage = PrefabStageUtility.GetCurrentPrefabStage();
        if (stage != null && stage.scene.isDirty) dirty.Add(stage.assetPath);
        if (dirty.Count > 0) throw new InvalidOperationException("Unsaved changes: " + string.Join(", ", dirty));

        if (wave == null) throw new ArgumentException("Select a saved Wave prefab.", nameof(wave));
        string path = AssetDatabase.GetAssetPath(wave);
        if (string.IsNullOrEmpty(path) && stage != null && wave.gameObject.scene == stage.scene) path = stage.assetPath;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null || !prefab.TryGetComponent<Wave>(out _))
            throw new ArgumentException("Select a saved Wave prefab, or open its saved Prefab Stage.");
        var mode = AssetDatabase.LoadAssetAtPath<InfiniteModeConfig>(ModePath);
        var environment = mode?.environment;
        var sceneAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath);
        if (environment == null || sceneAsset == null || plan?.IsValid() != true)
            throw new InvalidOperationException("Missing Fighting, the Infinite environment, or a valid anomaly plan.");
        foreach (UnityEngine.Object asset in new UnityEngine.Object[] { prefab, environment, sceneAsset, mode,
            AssetDatabase.LoadMainAssetAtPath("Assets/Resources/ProjectContext.prefab") })
            if (asset != null && EditorUtility.IsDirty(asset)) throw new InvalidOperationException("Unsaved asset: " + AssetDatabase.GetAssetPath(asset));

        SessionState.SetString(PriorStartKey, AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
        SessionState.SetBool(StartingKey, true);
        SessionState.SetString(BattleAnomalyTestLaunch.WaveKey, path);
        SessionState.SetString(BattleAnomalyTestLaunch.LevelKey, AssetDatabase.GetAssetPath(environment));
        SessionState.SetString(BattleAnomalyTestLaunch.PlanKey, JsonUtility.ToJson(plan));
        EditorSceneManager.playModeStartScene = sceneAsset;
        EditorApplication.isPlaying = true;
    }

    [MenuItem("Tools/Battle Anomalies/Restart Test Battle", true)]
    private static bool CanRestart() => Application.isPlaying && BattleAnomalyTestLaunch.IsActive;

    [MenuItem("Tools/Battle Anomalies/Restart Test Battle")]
    private static void Restart()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(LevelLoader.FightingSceneName);
    }

    [MenuItem("Tools/Battle Anomalies/Measure Selected Wave", true)]
    private static bool CanMeasureSelected() => !Application.isPlaying && SelectedWave() != null;

    private static Wave SelectedWave()
    {
        var selected = Selection.activeObject as GameObject ?? Selection.activeGameObject;
        return selected != null ? selected.GetComponentInParent<Wave>(true) : null;
    }

    [MenuItem("Tools/Battle Anomalies/Measure Selected Wave")]
    private static void MeasureSelected()
    {
        var wave = SelectedWave();
        var catalog = AssetDatabase.LoadAssetAtPath<BattleAnomalyCatalog>(CatalogPath);
        var plan = BattleAnomalyPlan.Create(2048, catalog.definitions);
        UnityEngine.Debug.Log(Measure(wave, new Vector3(0f, -3f, 0f), plan), wave);
    }

    public static string Measure(Wave wave, Vector3 target, BattleAnomalyPlan plan)
    {
        if (wave == null || Application.isPlaying)
            throw new ArgumentException("Choose a Wave in Edit Mode.");
        const float halfway = 4f;
        float end = Mathf.Max(8f, (plan?.Find(BattleAnomalyKind.SpatialPortals)?.portals.lifetime.y ?? 0f) + 2f);
        var previewScene = EditorSceneManager.NewPreviewScene();
        try
        {
            var copy = UnityEngine.Object.Instantiate(wave);
            SceneManager.MoveGameObjectToScene(copy.gameObject, previewScene);
            Sample(copy, target, plan, halfway, end, false); // Load code, camera and common queries before timing.
            var baseline = Sample(copy, target, null, halfway, end, false);
            var effects = Sample(copy, target, plan, halfway, end, true);
            return $"{wave.name} · same wave and wave seed · {end:0}s simulated\n"
                + $"Baseline {baseline.ms:0.0} ms / {baseline.bytes:N0} managed bytes / {baseline.bullets} projectiles\n"
                + $"Selected {effects.ms:0.0} ms / {effects.bytes:N0} managed bytes / {effects.bullets} projectiles\n"
                + $"Snapshot replay: {(effects.match ? "identical" : "DIFFERENT")} · {effects.ricochets} live ricochets\n"
                + "Editor simulation only. Timings exclude setup, rendering and snapshot capture/restore.";
        }
        finally { EditorSceneManager.ClosePreviewScene(previewScene); }
    }

    private static (double ms, long bytes, int bullets, bool match, int ricochets) Sample(
        Wave wave, Vector3 target, BattleAnomalyPlan plan, float halfway, float end, bool replay)
    {
        using var preview = new WaveConductorShootingPreview(wave, target, spawnSeed: 17, anomalyPlan: plan);
        preview.EnableSnapshots();
        preview.PrepareInitialState();
        long start = Stopwatch.GetTimestamp();
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        preview.AdvanceTo(halfway, double.PositiveInfinity, false, maxSteps: 10000, deferPresentation: true);
        double ms = (Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency;
        long bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
        using var snapshot = replay ? preview.CaptureSnapshot() : null;
        start = Stopwatch.GetTimestamp();
        allocated = GC.GetAllocatedBytesForCurrentThread();
        preview.AdvanceTo(end, double.PositiveInfinity, false, maxSteps: 10000, deferPresentation: true);
        ms += (Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency;
        bytes += GC.GetAllocatedBytesForCurrentThread() - allocated;
        int count = preview.ProjectileCount;
        if (!replay) return (ms, bytes, count, true, 0);
        var fingerprint = preview.ProjectileWorld.ProjectileFingerprint();
        bool fullState = preview.Anomalies?.PortalSettings != null
            || plan?.Find(BattleAnomalyKind.IndestructibleProjectiles) != null;
        string projectileState = fullState ? preview.ProjectileWorld.ProjectileFingerprint(true) : fingerprint;
        string state = JsonUtility.ToJson(preview.Anomalies?.Capture());
        if (snapshot == null) throw new InvalidOperationException("Preview did not capture the replay snapshot.");
        snapshot.Restore();
        preview.AdvanceTo(end, double.PositiveInfinity, false, maxSteps: 10000, deferPresentation: true);
        bool identical = count == preview.ProjectileCount && state == JsonUtility.ToJson(preview.Anomalies?.Capture())
            && projectileState == preview.ProjectileWorld.ProjectileFingerprint(fullState);
        return (ms, bytes, count, identical, string.IsNullOrEmpty(fingerprint) ? 0 : fingerprint.Split('|').Length);
    }
}

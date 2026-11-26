using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>One isolated, unsaved editor rig using the gameplay emitter, buffer and renderer.</summary>
[InitializeOnLoad]
public static class PixelTrailLivePreview
{
    public enum MovementMode { Stationary, SimulatedMovement }
    private sealed class Group
    {
        public PixelTrailSystem System;
        public PixelTrailRenderer Renderer;
        public MeshFilter Mesh;
        public Material Material;
    }
    private sealed class Source
    {
        public ShipPixelTrailMount Mount;
        public PixelTrailEmitter Emitter;
    }
    private static readonly List<Group> groups = new();
    private static readonly List<Source> sources = new();
    private static readonly Dictionary<PixelTrailProfile, string> profileSnapshots = new();
    private static ShipPixelTrailController target;
    private static Scene previewScene;
    private static string controllerSnapshot;
    private static double lastTime, nextConfigurationCheck;
    private static Vector2 virtualPosition;
    private static bool configurationDirty;
    private static PixelTrailProfile previewProfile;
    private static Color previewColor = Color.cyan;
    private static MovementMode movement;
    private static Vector2 movementVelocity = Vector2.up * 2f;
    public static bool IsRunning => target != null;
    public static bool IsPaused { get; private set; }
    public static string Status { get; private set; } = "Stopped";
    public static ShipPixelTrailController Target => target;
    public static int SourceCount => sources.Count;
    public static int ParticleCount
    {
        get { int count = 0; foreach (var group in groups) count += group.System.Buffer.Count; return count; }
    }
    public static PixelTrailProfile PreviewProfile
    {
        get => previewProfile;
        set { if (previewProfile == value) return; previewProfile = value; RequestRebuild(); }
    }
    public static Color PreviewColor
    {
        get => previewColor;
        set { if (previewColor == value) return; previewColor = value; RequestRebuild(); }
    }
    public static MovementMode Movement
    {
        get => movement;
        set { if (movement == value) return; movement = value; RequestRebuild(); }
    }
    public static Vector2 MovementVelocity
    {
        get => movementVelocity;
        set { if (movementVelocity == value) return; movementVelocity = value; RequestRebuild(); }
    }

    static PixelTrailLivePreview()
    {
        AssemblyReloadEvents.beforeAssemblyReload += Stop;
        EditorApplication.quitting += Stop;
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
        EditorSceneManager.sceneClosing += OnSceneClosing;
        EditorSceneManager.activeSceneChangedInEditMode += OnSceneChanged;
        PrefabStage.prefabStageClosing += OnPrefabClosing;
        Undo.undoRedoPerformed += RequestRebuild;
    }

    public static void Start(ShipPixelTrailController controller)
    {
        Stop();
        if (controller == null || EditorUtility.IsPersistent(controller) || EditorApplication.isPlayingOrWillChangePlaymode)
        { Status = "Open a ship prefab or select a scene instance in Edit Mode."; return; }
        target = controller;
        lastTime = EditorApplication.timeSinceStartup;
        configurationDirty = true;
        EditorApplication.update += Update;
        RenderPipelineManager.beginCameraRendering += Render;
        Camera.onPreCull += RenderBuiltIn;
        Update();
    }

    public static void Stop()
    {
        EditorApplication.update -= Update;
        RenderPipelineManager.beginCameraRendering -= Render;
        Camera.onPreCull -= RenderBuiltIn;
        ReleaseRig();
        target = null;
        IsPaused = false;
        Status = "Stopped";
        SceneView.RepaintAll();
    }

    public static void TogglePause()
    {
        IsPaused = !IsPaused;
        lastTime = EditorApplication.timeSinceStartup;
        // Do not bridge an engine moved while the preview was paused.
        foreach (var source in sources) source.Emitter.ResetPath();
        Status = IsPaused ? "Paused" : "Running";
        SceneView.RepaintAll();
    }
    public static void Reset() { if (IsRunning) { configurationDirty = true; lastTime = EditorApplication.timeSinceStartup; } }
    public static void RequestRebuild() => configurationDirty = true;

    private static void OnPlayModeChanged(PlayModeStateChange state) { if (state == PlayModeStateChange.ExitingEditMode) Stop(); }
    private static void OnSceneClosing(Scene scene, bool removing) { if (target != null && target.gameObject.scene == scene) Stop(); }
    private static void OnSceneChanged(Scene previous, Scene next) => Stop();
    private static void OnPrefabClosing(PrefabStage stage) => Stop();

    private static bool ConfigurationChanged()
    {
        string json = EditorJsonUtility.ToJson(target);
        bool changed = json != controllerSnapshot;
        controllerSnapshot = json;
        foreach (var mount in target.Mounts)
        {
            var profile = previewProfile != null ? previewProfile : mount?.profile;
            if (profile == null) continue;
            json = EditorJsonUtility.ToJson(profile);
            if (!profileSnapshots.TryGetValue(profile, out string previous) || previous != json) changed = true;
            profileSnapshots[profile] = json;
        }
        return changed;
    }

    private static void Update()
    {
        if (target == null || !target.gameObject.scene.IsValid() || EditorApplication.isPlayingOrWillChangePlaymode)
        { Stop(); return; }
        double now = EditorApplication.timeSinceStartup;
        float delta = Mathf.Clamp((float)(now - lastTime), 0f, .05f);
        lastTime = now;
        try
        {
            if (now >= nextConfigurationCheck)
            {
                configurationDirty |= ConfigurationChanged();
                nextConfigurationCheck = now + .15;
            }
            if (configurationDirty) { configurationDirty = false; Rebuild(); ConfigurationChanged(); }
            if (IsPaused || sources.Count == 0) return;
            if (movement == MovementMode.SimulatedMovement) virtualPosition += movementVelocity * delta;
            foreach (var source in sources)
            {
                var point = source.Mount.point;
                if (point == null) { configurationDirty = true; continue; }
                source.Emitter.transform.SetPositionAndRotation(point.position + (Vector3)virtualPosition, point.rotation);
                source.Emitter.emitting = target.isActiveAndEnabled && point.gameObject.activeInHierarchy && source.Mount.emissionEnabled;
            }
            foreach (var group in groups) group.System.TickEditorPreview(delta);
            SceneView.RepaintAll();
        }
        catch (Exception exception)
        {
            Stop();
            Status = exception.Message;
            Debug.LogException(exception);
        }
    }

    private static GameObject Temporary(string name)
    {
        var root = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave };
        SceneManager.MoveGameObjectToScene(root, previewScene);
        return root;
    }

    private static void Rebuild()
    {
        ReleaseRig();
        virtualPosition = Vector2.zero;
        previewScene = EditorSceneManager.NewPreviewScene();
        var byProfile = new Dictionary<PixelTrailProfile, Group>();
        bool invalid = false;
        foreach (var mount in target.Mounts)
        {
            if (mount?.point == null || mount.point == target.transform || !mount.point.IsChildOf(target.transform)) continue;
            var profile = previewProfile != null ? previewProfile : mount.profile;
            if (profile == null) continue; // None has no profile and emits nothing.
            if (!profile.IsValid) { invalid = true; continue; }
            if (!byProfile.TryGetValue(profile, out var group))
            {
                var root = Temporary("Pixel Trail Live Preview Group");
                var system = root.AddComponent<PixelTrailSystem>();
                system.SetProfileBeforeInitialization(profile);
                system.SetModifiersBeforeInitialization(target.GlobalTrailSettings.Modifiers);
                var renderer = root.GetComponent<PixelTrailRenderer>();
                renderer.SetRuntimePalette(PixelTrailPalette.Create(profile, previewColor));
                system.InitializeEditorPreview();
                var material = new Material(profile.material) { hideFlags = HideFlags.HideAndDontSave };
                root.GetComponent<MeshRenderer>().enabled = false;
                var mesh = root.GetComponent<MeshFilter>();
                mesh.sharedMesh.hideFlags = HideFlags.HideAndDontSave;
                group = new Group { System = system, Renderer = renderer, Mesh = mesh, Material = material };
                groups.Add(group); byProfile.Add(profile, group);
            }
            var point = Temporary("Pixel Trail Live Preview Engine");
            point.transform.SetPositionAndRotation(mount.point.position, mount.point.rotation);
            var emitter = point.AddComponent<PixelTrailEmitter>();
            emitter.InitializeEditorPreview();
            emitter.clearOnStop = false;
            // Distance/Hybrid keep their actual scheduler semantics in stationary mode.
            emitter.sustainWhileStationary = false;
            emitter.intensityMultiplier = PixelTrailModifiers.NonNegative(target.GlobalTrailSettings.baseIntensity)
                * PixelTrailModifiers.NonNegative(mount.intensityMultiplier);
            emitter.overrideDirection = mount.overrideDirection;
            emitter.localDirection = mount.emissionDirection;
            emitter.seedOffset = mount.seedOffset;
            emitter.ConfigureSpeedResponse(mount.speedAffectsEmission ? mount.emissionOverSpeed : null,
                mount.referenceSpeed, mount.minimumEmissionMultiplier);
            emitter.BindSystem(group.System, null);
            group.System.Register(emitter);
            sources.Add(new Source { Mount = mount, Emitter = emitter });
        }
        Status = invalid ? "Invalid profile skipped; fix its Inspector settings." : sources.Count == 0 ? "No configured engines / None" : IsPaused ? "Paused" : "Running";
        SceneView.RepaintAll();
    }

    private static void ReleaseRig()
    {
        foreach (var group in groups)
        {
            if (group.Renderer != null) group.Renderer.ReleaseEditorPreviewResources();
            if (group.Material != null) UnityEngine.Object.DestroyImmediate(group.Material);
        }
        groups.Clear(); sources.Clear(); profileSnapshots.Clear();
        if (previewScene.IsValid()) EditorSceneManager.ClosePreviewScene(previewScene);
        previewScene = default;
    }

    private static void RenderBuiltIn(Camera camera)
    {
        if (GraphicsSettings.currentRenderPipeline == null) Draw(camera);
    }
    private static void Render(ScriptableRenderContext context, Camera camera) => Draw(camera);
    private static void Draw(Camera camera)
    {
        if (camera.cameraType != CameraType.SceneView || target == null) return;
        Matrix4x4 matrix = Matrix4x4.Translate(-(Vector3)virtualPosition);
        foreach (var group in groups)
        {
            var mesh = group.Mesh.sharedMesh;
            if (mesh != null && mesh.vertexCount > 0)
                Graphics.DrawMesh(mesh, matrix, group.Material, target.gameObject.layer, camera, 0, null,
                    ShadowCastingMode.Off, false, null, LightProbeUsage.Off);
        }
    }

    public static void DrawInspector(ShipPixelTrailController controller)
    {
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Pixel Trail Live Preview", EditorStyles.boldLabel);
        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || EditorUtility.IsPersistent(controller)))
        {
            PreviewProfile = (PixelTrailProfile)EditorGUILayout.ObjectField(new GUIContent("Preview Profile", "Empty uses each engine's authored profile."), previewProfile, typeof(PixelTrailProfile), false);
            PreviewColor = EditorGUILayout.ColorField("Preview Color", previewColor);
            Movement = (MovementMode)EditorGUILayout.EnumPopup("Movement", movement);
            if (movement == MovementMode.SimulatedMovement) MovementVelocity = EditorGUILayout.Vector2Field("Preview Movement Speed", movementVelocity);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Start Preview")) Start(controller);
                using (new EditorGUI.DisabledScope(target != controller))
                {
                    if (GUILayout.Button("Stop Preview")) Stop();
                    if (GUILayout.Button(IsPaused ? "Resume" : "Pause")) TogglePause();
                    if (GUILayout.Button("Reset")) Reset();
                }
            }
        }
        EditorGUILayout.HelpBox(target == controller ? Status + " — " + sources.Count + " engines. Profile edits refresh automatically; particles reset on configuration changes."
            : "Scene View only. Temporary profile/color; no ship or save data is modified. Empty profile uses engine defaults. None has no emitting profile.", MessageType.Info);
    }
}

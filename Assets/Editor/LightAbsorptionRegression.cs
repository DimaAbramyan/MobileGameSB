using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

public static class LightAbsorptionRegression
{
    public static void RenderedShapeAndLifetime()
    {
        var settings = Plan().Find(BattleAnomalyKind.LightAbsorption).lightAbsorption;
        Require(settings.circleRadius == .5f && settings.coneRange == 4f && settings.coneAngle == 40f
            && settings.leftOffset == 25f && settings.rightOffset == 25f, "Default geometry");
        using var fixture = new RenderFixture();
        var playerObject = fixture.Create("Inactive player");
        playerObject.SetActive(false);
        var player = playerObject.AddComponent<PlayerController>();
        playerObject.AddComponent<ShipSelect>();
        var first = playerObject.AddComponent<ParentShip>();
        var secondObject = fixture.Create("Inactive other ship");
        secondObject.SetActive(false);
        var second = secondObject.AddComponent<ParentShip>();
        SetPlayerField(player, "gameplayCamera", fixture.Camera);
        SetPlayerField(player, "currentShip", first);
        Vector2 left = settings.ConeDirection(Vector2.up, true);
        Vector2 right = settings.ConeDirection(Vector2.up, false);

        foreach (int renderer in new[] { 1, 0 })
        {
            fixture.Camera.GetUniversalAdditionalCameraData().SetRenderer(renderer);
            using (new BattleAnomalyRuntime(playerObject.transform, Plan(), null, player, null, null))
            {
                foreach (int resolution in new[] { 256, 512 })
                {
                    fixture.Resize(resolution, resolution);
                    fixture.Render();
                    fixture.Bright(new Vector2(0f, -.35f), "Circle center");
                    fixture.Dark(new Vector2(0f, -.68f), "Circle exterior");
                    fixture.Bright(left * 3.85f, "Left cone range");
                    fixture.Bright(right * 3.85f, "Right cone range");
                    fixture.Dark(left * 4.18f, "Outside cone range");
                    fixture.Dark(Vector2.up * 2.5f, "Gap between cones");
                    float edge = fixture.Pixel(new Vector2(0f, -.5f)).r;
                    Require(edge > .33f && edge < .94f, $"Feather (renderer {renderer}): {edge}");
                }
                first.transform.position = new Vector3(-1.8f, 1.2f);
                fixture.Render();
                fixture.Bright(first.transform.position, "Move between simulation ticks");
                fixture.Dark(Vector2.zero, "Old position after moving");
                second.transform.position = new Vector3(2f, -1.7f);
                second.transform.up = Vector3.down;
                SetPlayerField(player, "currentShip", second);
                fixture.Render();
                fixture.Bright(second.transform.position, "New active ship");
                fixture.Bright((Vector2)second.transform.position - left * 1.5f, "Cones use the active ship forward");
                fixture.Dark(first.transform.position, "Inactive ship");
            }
            fixture.Render();
            fixture.Bright(new Vector2(0f, -2.8f), "Cleanup leaves camera color intact");
            first.transform.position = Vector3.zero;
            SetPlayerField(player, "currentShip", first);
        }
    }

    public static void ProjectilesTelegraphAndHud()
    {
        using var fixture = new RenderFixture();
        fixture.Resize(320, 320);
        fixture.Camera.cullingMask = ~0;
        fixture.Camera.backgroundColor = Color.black;
        fixture.Camera.GetUniversalAdditionalCameraData().SetRenderer(1);
        var focus = fixture.Create("Light focus");
        using var view = new LightAbsorptionView(new LightAbsorptionSettings(), focus.transform);
        view.Attach(fixture.Camera, fixture.Camera);
        using var projectiles = new EnemyProjectilePreviewWorld();
        var bullet = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefub/Enemy Projectiles/Bullet.prefab").GetComponent<EnemyBullet>();
        var bulletPosition = new Vector2(-2f, -3f);
        var settings = new EnemyLaserSettings();
        SetField(settings, "predictionMode", EnemyLaserPredictionMode.InitialPosition);
        SetField(settings.Geometry, "lengthMode", EnemyLaserLengthMode.Custom);
        SetField(settings.Geometry, "laserLength", 6f);
        SetField(settings.Geometry, "laserWidth", .35f);
        var beam = new EnemyProjectileSpawnRequest(null, new Vector3(-3f, -2f), Vector3.right,
            1f, 0f, default, 0f, null, default, 0f, 0f, null, 0f, laser: settings);
        var shot = new EnemyProjectileSpawnRequest(bullet, bulletPosition, Vector3.up,
            1f, 0f, default, 0f, null, default, 0f, 0f, null, 0f, baseSize: 2f);
        projectiles.Spawn(new List<EnemyProjectileSpawnRequest> { shot, beam });
        Require(projectiles.Count == 2, "Fixture spawned an ECS projectile and an actual laser");
        RenderPipelineManager.beginCameraRendering += Draw;
        try
        {
            Compare(.4f, "Telegraph");
            Compare(1.2f, "Laser");
        }
        finally { RenderPipelineManager.beginCameraRendering -= Draw; }

        var battle = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Fighting/Fighting.unity");
        try
        {
            int overlays = 0;
            foreach (var root in battle.GetRootGameObjects())
            foreach (var canvas in root.GetComponentsInChildren<Canvas>(true))
            {
                if (!canvas.isRootCanvas) continue;
                Require(canvas.renderMode != RenderMode.ScreenSpaceCamera, $"HUD canvas is on a world camera: {canvas.name}");
                if (canvas.renderMode == RenderMode.ScreenSpaceOverlay) overlays++;
            }
            Require(overlays > 0, "Battle HUD uses overlay composition after the camera mask");
        }
        finally { EditorSceneManager.ClosePreviewScene(battle); }

        void Draw(ScriptableRenderContext _, Camera camera)
        {
            if (camera == fixture.Camera) projectiles.Draw(camera);
        }

        void Compare(float time, string phase)
        {
            projectiles.Step(time, .001f, new Vector3(9f, 9f), fixture.Camera);
            projectiles.CaptureRenderState();
            view.Visible = false;
            fixture.Render();
            float shotBefore = fixture.PeakNear(bulletPosition);
            float beamBefore = fixture.PeakNear(new Vector2(0f, -2f));
            view.Visible = true;
            fixture.Render();
            Require(shotBefore > .1f && fixture.PeakNear(bulletPosition) < shotBefore * .5f,
                $"ECS projectile is rendered and dimmed during {phase} (before {shotBefore:F3})");
            Require(beamBefore > .1f && fixture.PeakNear(new Vector2(0f, -2f)) < beamBefore * .5f,
                $"{phase} is rendered and dimmed (before {beamBefore:F3})");
        }
    }

    public static void PreviewReplayAndCompatibility()
    {
        var plan = Plan(all: true);
        Require(plan.HasAnomalies && plan.IsValid() && plan.entries.Length == 6, "Compatible catalog");
        using var fixture = new RenderFixture();
        fixture.Resize(256, 256);
        var wave = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Waves/2/2_3_extrime.prefab");
        var copy = Object.Instantiate(wave, fixture.Root.transform);
        using var preview = new WavePreviewPlayer(copy.GetComponent<Wave>(), 3f, Vector3.zero) { AnomalyPlan = plan };
        Vector3 later = new(2f, -1f);
        preview.SetTargetPositionAtTime(1f, later);
        Seek(2f);
        var simulation = preview.Simulation;
        Require(simulation != null && simulation.Anomalies.Portals.IsActive
            && simulation.Anomalies.Nebula != null && plan.Find(BattleAnomalyKind.Ricochet) != null,
            "Portals, nebulae and ricochet loaded into the preview");
        var field = typeof(WaveConductorShootingPreview).GetField("lightAbsorption", BindingFlags.Instance | BindingFlags.NonPublic);
        ((LightAbsorptionView)field.GetValue(simulation)).Attach(fixture.Camera, fixture.Camera);
        fixture.Render();
        fixture.Bright(later, "Mask follows the recorded target");
        fixture.Dark(Vector2.zero, "Mask moved away from the initial point");
        Seek(0f);
        ((LightAbsorptionView)field.GetValue(preview.Simulation)).Attach(fixture.Camera, fixture.Camera);
        fixture.Render();
        fixture.Bright(Vector2.zero, "Mask follows rewind");
        fixture.Dark(later, "Future point is no longer lit");

        void Seek(float time)
        {
            preview.Seek(time);
            for (int attempt = 0; attempt < 100 && preview.IsLoading; attempt++) preview.Update(0d);
            Require(!preview.IsLoading && Mathf.Abs(preview.CurrentTime - time) < .03f, "Preview seek");
        }
    }

    public static void Benchmark()
    {
        using var fixture = new RenderFixture();
        fixture.Camera.GetUniversalAdditionalCameraData().SetRenderer(1);
        fixture.Resize(720, 1280);
        var focus = fixture.Create("Light focus");
        using var view = new LightAbsorptionView(new LightAbsorptionSettings(), focus.transform);
        view.Attach(fixture.Camera, fixture.Camera);
        const int samples = 7, frames = 24;
        double[] baseline = new double[samples], enabled = new double[samples];
        for (int sample = -2; sample < 2 * samples; sample++)
        {
            view.Visible = (sample & 1) != 0;
            long start = Stopwatch.GetTimestamp();
            for (int i = 0; i < frames; i++) fixture.Submit();
            fixture.Readback(); // Wait for the submitted work in both cases.
            if (sample >= 0)
                (view.Visible ? enabled : baseline)[sample / 2] =
                    (Stopwatch.GetTimestamp() - start) * 1000d / (Stopwatch.Frequency * frames);
        }
        Array.Sort(baseline);
        Array.Sort(enabled);
        Debug.Log(FormattableString.Invariant(
            $"Light Absorption benchmark, 720x1280, {samples} x {frames} renders per case: baseline {baseline[3]:F3} ms/render, enabled {enabled[3]:F3} ms/render. Unity Editor {SystemInfo.graphicsDeviceType}, CPU submission plus synchronized GPU completion."));
    }

    private sealed class RenderFixture : IDisposable
    {
        private readonly Scene scene = EditorSceneManager.NewPreviewScene();
        private readonly UniversalRenderPipeline.SingleCameraRequest request = new();
        private RenderTexture output;
        private Texture2D readback;
        public readonly GameObject Root;
        public readonly Camera Camera;

        public RenderFixture()
        {
            Root = new GameObject("Light Absorption render fixture");
            SceneManager.MoveGameObjectToScene(Root, scene);
            Camera = Create("Fixture camera").AddComponent<Camera>();
            Camera.enabled = false;
            Camera.orthographic = true;
            Camera.orthographicSize = 5f;
            Camera.clearFlags = CameraClearFlags.SolidColor;
            Camera.backgroundColor = Color.white;
            Camera.cullingMask = 0;
            Camera.allowHDR = Camera.allowMSAA = false;
            Camera.transform.position = new Vector3(0f, 0f, -10f);
        }

        public GameObject Create(string name)
        {
            var item = new GameObject(name);
            item.transform.SetParent(Root.transform, false);
            return item;
        }

        public void Resize(int width, int height)
        {
            Camera.targetTexture = null;
            if (output != null) Object.DestroyImmediate(output);
            if (readback != null) Object.DestroyImmediate(readback);
            output = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            readback = new Texture2D(width, height, TextureFormat.RGBA32, false, true);
            Camera.targetTexture = request.destination = output;
        }

        public void Submit() => RenderPipeline.SubmitRenderRequest(Camera, request);
        public void Render() { Submit(); Readback(); }

        public void Readback()
        {
            var previous = RenderTexture.active;
            RenderTexture.active = output;
            readback.ReadPixels(new Rect(0, 0, output.width, output.height), 0, 0);
            RenderTexture.active = previous;
        }

        public Color Pixel(Vector2 world)
        {
            var uv = Camera.WorldToViewportPoint(world);
            return readback.GetPixel(Mathf.FloorToInt(uv.x * output.width), Mathf.FloorToInt(uv.y * output.height));
        }

        public float PeakNear(Vector2 world)
        {
            float peak = 0f;
            for (int y = -2; y <= 2; y++)
            for (int x = -2; x <= 2; x++)
                peak = Mathf.Max(peak, Pixel(world + new Vector2(x, y) * .035f).maxColorComponent);
            return peak;
        }

        public void Bright(Vector2 point, string name)
        {
            float actual = Pixel(point).r;
            Require(actual > .96f, $"{name} should be lit ({actual:F3})");
        }

        public void Dark(Vector2 point, string name)
        {
            float actual = Pixel(point).r;
            Require(actual < .42f, $"{name} should be dark ({actual:F3})");
        }

        public void Dispose()
        {
            Camera.targetTexture = null;
            if (output != null) Object.DestroyImmediate(output);
            if (readback != null) Object.DestroyImmediate(readback);
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    private static BattleAnomalyPlan Plan(bool all = false)
    {
        var catalog = AssetDatabase.LoadAssetAtPath<BattleAnomalyCatalog>(BattleAnomalyEditorTools.CatalogPath);
        Require(catalog != null, "Anomaly catalog");
        var definition = Array.Find(catalog.definitions, entry => entry != null && entry.stableId == "light-absorption");
        Require(definition != null && definition.russianTitle == "Поглощение света", "Catalog and localization");
        Require(Array.Exists(catalog.testPresets, preset => preset.label == "Light Absorption"
            && preset.definitions.Length == 1 && preset.definitions[0] == definition), "Preview preset");
        return BattleAnomalyPlan.Create(2048, all ? catalog.definitions : new[] { definition });
    }

    private static void SetPlayerField(PlayerController player, string field, object value) =>
        typeof(PlayerController).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(player, value);

    private static void SetField(object target, string field, object value) =>
        target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);

    private static void Require(bool success, string description)
    {
        if (!success) throw new InvalidOperationException("Light Absorption: " + description);
    }
}

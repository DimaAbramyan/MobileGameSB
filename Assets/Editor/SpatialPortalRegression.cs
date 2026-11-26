using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

public static class SpatialPortalRegression
{
    private static readonly Rect Bounds = new(-6f, -5f, 12f, 10f);
    private static SpatialPortalPair Pair => new()
    {
        First = new float2(-2f, 0f), Second = new float2(2f, 3f),
        Radius = .5f, MaximumLaserPasses = 3, Generation = 1
    };

    private static BattleAnomalyPlan Plan(int seed = 2048)
    {
        var catalog = AssetDatabase.LoadAssetAtPath<BattleAnomalyCatalog>(BattleAnomalyEditorTools.CatalogPath);
        var definition = Array.Find(catalog.definitions, value => value.stableId == "spatial-portals");
        Require(definition != null && definition.russianTitle == "Пространственные порталы", "Catalog and localization");
        return BattleAnomalyPlan.Create(seed, new[] { definition });
    }

    public static void SeedAndSnapshot()
    {
        for (int seed = -2; seed <= 2; seed++)
        {
            var plan = Plan(seed);
            var left = new BattleAnomalySimulation(plan);
            var right = new BattleAnomalySimulation(plan);
            left.Step(.02f, Bounds, default);
            var old = left.Portals;
            var saved = JsonUtility.FromJson<BattleAnomalySnapshot>(JsonUtility.ToJson(left.Capture()));
            Require(saved.IsValid() && saved.portalLife is >= 15f and <= 20f, "Initial snapshot and lifetime");
            Require(old.Fits(Bounds, plan.entries[0].settings.portals.boundaryPadding)
                && math.distance(old.First, old.Second) >= 3f, "Arena containment and separation");
            var expected = left.PredictPortals(Bounds, 20.5f);
            right.Restore(saved);
            for (int i = 0; i < 1025; i++)
            {
                left.Step(.02f, Bounds, default);
                right.Step(.02f, Bounds, default);
            }
            Require(left.Portals.Generation == 2 && !left.Portals.First.Equals(old.First)
                && !left.Portals.Second.Equals(old.Second), "Pair moves after expiry");
            Require(expected.First.Equals(left.Portals.First) && expected.Second.Equals(left.Portals.Second), "Forecast pair");
            Require(JsonUtility.ToJson(left.Capture()) == JsonUtility.ToJson(right.Capture()), "Serialized replay");
        }
        var cramped = new BattleAnomalySimulation(Plan());
        cramped.Step(10f, new Rect(0f, 0f, 1f, 1f), default);
        Require(!cramped.Portals.IsActive, "Impossible fit");
    }

    public static void ProjectileSweep()
    {
        using var world = new World("Portal ECS projectile regression");
        var manager = world.EntityManager;
        manager.SetComponentData(manager.CreateEntity(typeof(SpatialPortalPair)), Pair);
        var movement = world.GetOrCreateSystem<ProjectileMovementSystem>();
        var portals = world.GetOrCreateSystem<EnemyProjectilePortalSystem>();
        var playerMovement = world.GetOrCreateSystem<PlayerProjectileMovementSystem>();
        var enemy = Shot(manager, new float2(-5f, 0f), new float2(300f, 0f));
        var reverse = Shot(manager, new float2(5f, 3f), new float2(-300f, 0f));
        var excluded = Shot(manager, new float2(-5f, 0f), new float2(300f, 0f));
        manager.SetComponentData(excluded, new EnemyProjectileStaticData { ExcludeFromPortals = 1 });
        var shipAbility = manager.CreateEntity(typeof(PlayerContactAttackData), typeof(LocalTransform));
        manager.SetComponentData(shipAbility, LocalTransform.FromPosition(new float3(-5f, 0f, 0f)));
        var player = manager.CreateEntity(typeof(LocalTransform), typeof(PostTransformMatrix),
            typeof(PlayerProjectilePreviousPosition), typeof(PlayerProjectileVelocity), typeof(PlayerProjectileResolution),
            typeof(PlayerProjectileScaleState), typeof(PlayerProjectileDamage), typeof(PlayerProjectileStaticData),
            typeof(PlayerProjectileRemainingLifetime));
        manager.SetComponentData(player, LocalTransform.FromPosition(new float3(-5f, 0f, 0f)));
        manager.SetComponentData(player, new PlayerProjectileVelocity { Value = new float2(300f, 0f) });
        manager.SetComponentData(player, new PlayerProjectileDamage { Value = 123f });
        manager.SetComponentData(player, new PlayerProjectileRemainingLifetime { Value = 9f });
        var excludedPlayer = manager.Instantiate(player);
        manager.SetComponentData(excludedPlayer, new PlayerProjectileStaticData { ExcludeFromPortals = 1 });

        world.SetTime(new Unity.Core.TimeData(.02, .02f));
        movement.Update(world.Unmanaged);
        portals.Update(world.Unmanaged);
        playerMovement.Update(world.Unmanaged);
        var destination = manager.GetComponentData<LocalTransform>(enemy).Position.xy;
        Require(math.distance(destination, new float2(6f, 3f)) < .001f, "Fast enemy projectile teleports and consumes overshoot");
        Require(math.distance(manager.GetComponentData<LocalTransform>(reverse).Position.xy, new float2(-6f, 0f)) < .001f,
            "Reverse direction");
        Require(manager.GetComponentData<EnemyProjectileVelocity>(enemy).Value.x == 300f
            && manager.GetComponentData<EnemyProjectileRemainingLifetime>(enemy).Value == 7f
            && manager.GetComponentData<EnemyProjectileDamage>(enemy).Value == 12f, "Enemy projectile properties");
        Require(math.distance(manager.GetComponentData<LocalTransform>(player).Position.xy, destination) < .001f
            && manager.GetComponentData<PlayerProjectileDamage>(player).Value == 123f
            && manager.GetComponentData<PlayerProjectileVelocity>(player).Value.x == 300f
            && manager.GetComponentData<PlayerProjectileRemainingLifetime>(player).Value == 9f, "Player projectile properties");
        Require(manager.GetComponentData<LocalTransform>(excluded).Position.x < 1.01f
            && manager.GetComponentData<LocalTransform>(excludedPlayer).Position.x < 1.01f
            && manager.GetComponentData<LocalTransform>(shipAbility).Position.x == -5f, "Trail and ability exclusions");
        var previous = manager.GetComponentData<EnemyProjectilePreviousPosition>(enemy);
        var intersects = typeof(ProjectileInterceptorSystem).GetMethod("IntersectsPortalSweep", BindingFlags.Static | BindingFlags.NonPublic);
        bool Hits(float2 point) => (bool)intersects.Invoke(null, new object[] { previous, destination, Target(point, 1), 0f });
        Require(Hits(new float2(-3f, 0f)) && Hits(new float2(3f, 3f)) && !Hits(new float2(0f, 1.5f)), "Sweep gap");
        Require(!SpatialPortalGeometry.TryTransit(Pair, previous.Value, new float2(10f, 0f), out _, out _)
            && !SpatialPortalGeometry.TryTransit(Pair, Pair.Second, new float2(1f, 0f), out _, out _),
            "Exit clearance and spawn inside a portal");
    }

    public static void Ricochet()
    {
        var pair = Pair;
        float2 result = EnemyProjectileScreenBounce.ResolveLimitedWithPortal(new float2(-4f, 0f),
            new float2(5f, 0f), new float2(-6f, -5f), new float2(6f, 5f), EnemyChildAttackBoundaries.All, 1,
            pair, out var sign, out _, out int bounces, out var entry, out var exit);
        Require(entry.Exists && exit.y == 3f && bounces == 1 && sign.x == -1f && result.y == 3f,
            "Portal before ricochet");
        result = EnemyProjectileScreenBounce.ResolveLimitedWithPortal(new float2(5f, 3f),
            new float2(11f, 3f), new float2(-6f, -5f), new float2(6f, 5f), EnemyChildAttackBoundaries.All, 1,
            pair, out sign, out _, out bounces, out entry, out exit, .9f);
        Require(entry.Exists && entry.Fraction > 1f / 6f && exit.y == 0f && bounces == 1
            && sign.x == -1f && result.y == 0f, "Ricochet before portal, including speed multiplier");
    }

    public static void LaserTelegraphAndDamage()
    {
        using var world = new World("Portal laser regression");
        var manager = world.EntityManager;
        var registry = manager.CreateEntity(typeof(EnemyProjectileCollisionRegistryTag));
        var targets = manager.AddBuffer<EnemyProjectileCollisionTarget>(registry);
        targets.Add(Target(new float2(0f, 1.5f), 1));
        targets.Add(Target(new float2(3f, 3f), 2));
        targets.Add(Target(new float2(3f, -3f), 3));
        manager.AddBuffer<EnemyProjectileResolutionEvent>(registry);
        using var runtime = new EnemyLaserRuntime(manager) { Portals = Pair };
        var beam = manager.Instantiate(runtime.Template);
        var settings = new EnemyLaserSettings();
        Set(settings, "predictionMode", EnemyLaserPredictionMode.InitialPosition);
        Set(settings.Geometry, "lengthMode", EnemyLaserLengthMode.Custom);
        Set(settings.Geometry, "laserLength", 8f);
        var request = new EnemyProjectileSpawnRequest(null, new Vector3(-5f, 0f), Vector3.right,
            1f, 0f, default, 0f, null, default, 0f, 0f, null, 0f, laser: settings);
        runtime.Register(beam, request, 0f);
        runtime.Tick(.4f);
        var warning = manager.GetComponentData<EnemyLaserState>(beam);
        Require(warning.Telegraph != 0 && warning.Active == 0 && math.abs(warning.Length - 2.5f) < .001f,
            "Telegraph first segment");
        var moved = Pair;
        moved.Second.y = -3f;
        moved.Generation = 2;
        runtime.Portals = moved;
        runtime.Tick(.6f);
        var warningPath = Segments(runtime, "Segments");
        Require(warningPath.Count == 2 && warningPath[1].Start.y == -3f, "Frozen telegraph reroutes");
        var warningExit = warningPath[1];
        RequireSegmentPose(manager, runtime, warningExit);
        runtime.Tick(1.1f);
        var activePath = Segments(runtime, "Segments");
        var events = manager.GetBuffer<EnemyProjectileResolutionEvent>(registry);
        Require(activePath.Count == 2 && activePath[1].Start.Equals(warningExit.Start)
            && events.Length == 1 && events[0].TargetId == 3, "Telegraph path and damage agree; gap is safe");
        events.Clear();
        runtime.Portals = Pair;
        runtime.Tick(1.2f);
        activePath = Segments(runtime, "Segments");
        events = manager.GetBuffer<EnemyProjectileResolutionEvent>(registry);
        Require(activePath[1].Start.y == 3f && events.Length == 1 && events[0].TargetId == 2, "Live beam reroutes");
        RequireSegmentPose(manager, runtime, activePath[1]);

        var futureSettings = new EnemyLaserSettings();
        Set(futureSettings.Geometry, "lengthMode", EnemyLaserLengthMode.Custom);
        Set(futureSettings.Geometry, "laserLength", 8f);
        var forecast = manager.Instantiate(runtime.Template);
        runtime.Register(forecast, new EnemyProjectileSpawnRequest(null, new Vector3(-5f, 0f), Vector3.right,
            1f, 0f, default, 0f, null, default, 0f, 0f, null, 0f, laser: futureSettings), 2f);
        runtime.Tick(2.6f);
        Require(Segments(runtime, "PredictionSegments", 1).Count == 2, "Future-state telegraph renders both segments");

        var loop = Pair;
        loop.Second = new float2(-4f, 0f);
        var cap = new List<EnemyLaserState>();
        EnemyLaserGeometryUtility.BuildPath(new Vector2(-3f, 0f), Vector2.right, 80f, .2f,
            Bounds, default, cap, portals: loop);
        Require(cap.Count == loop.MaximumLaserPasses + 1, "Laser traversal cap");
    }

    public static void WavePreviewSnapshot()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Waves/2/2_3_extrime.prefab");
        Require(prefab != null && prefab.TryGetComponent<Wave>(out _), "Saved preview fixture");
        var plan = Plan();
        plan.entries[0].settings.portals.lifetime = new Vector2(.5f, .5f);
        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            var fixture = Object.Instantiate(prefab);
            SceneManager.MoveGameObjectToScene(fixture, scene);
            using var preview = new WaveConductorShootingPreview(fixture.GetComponent<Wave>(),
                new Vector3(0f, -2f), spawnSeed: 17, anomalyPlan: plan);
            preview.EnableSnapshots();
            preview.PrepareInitialState();
            preview.AdvanceTo(.4f, double.PositiveInfinity, false, maxSteps: 10000, deferPresentation: true);
            var original = preview.Anomalies.Portals;
            Require(original.Generation == 1, "Initial Preview pair");
            using var snapshot = preview.CaptureSnapshot();
            preview.AdvanceTo(1.6f, double.PositiveInfinity, false, maxSteps: 10000, deferPresentation: true);
            Require(preview.Anomalies.Portals.Generation > 1, "Preview rotates pair");
            string expected = JsonUtility.ToJson(preview.Anomalies.Capture());
            string projectiles = preview.ProjectileWorld.ProjectileFingerprint(true);
            snapshot.Restore();
            var manager = preview.ProjectileWorld.SimulationWorld.EntityManager;
            using var query = manager.CreateEntityQuery(typeof(SpatialPortalPair));
            Require(query.GetSingleton<SpatialPortalPair>().First.Equals(original.First), "Preview World pair after rewind");
            preview.AdvanceTo(1.6f, double.PositiveInfinity, false, maxSteps: 10000, deferPresentation: true);
            Require(expected == JsonUtility.ToJson(preview.Anomalies.Capture())
                && projectiles == preview.ProjectileWorld.ProjectileFingerprint(true), "Preview replay after rewind");
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    public static IEnumerator BattleLifecycle()
    {
        Require(Application.isPlaying, "Play Mode");
        var root = new GameObject("Portal battle fixture");
        root.SetActive(false);
        try
        {
            RunBattleFixture(root);
            yield return null;
            Require(root.transform.childCount == 1, "Both portal visuals removed");
            ProjectileSweep();
            LaserTelegraphAndDamage();
            PlayerBeam();
        }
        finally { Object.Destroy(root); }
    }

    public static void BattleLifecycleInEditor()
    {
        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            var root = new GameObject("Portal battle fixture");
            root.SetActive(false);
            SceneManager.MoveGameObjectToScene(root, scene);
            RunBattleFixture(root);
            Require(root.transform.childCount == 1, "Both portal visuals removed");
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    public static void PlayModePreflight()
    {
        InfiniteModeRegression.RunBuffPreflight();
        var catalog = AssetDatabase.LoadAssetAtPath<BattleAnomalyCatalog>(BattleAnomalyEditorTools.CatalogPath);
        Require(catalog != null && !EditorUtility.IsDirty(catalog), "Save the anomaly catalog before Play Mode");
        foreach (var definition in catalog.definitions)
            Require(definition != null && !EditorUtility.IsDirty(definition), "Save anomaly definitions before Play Mode");
    }

    private static void PlayerBeam()
    {
        var weaponObject = new GameObject("Player beam fixture");
        weaponObject.SetActive(false);
        var targetRoot = new GameObject("Beam collision fixtures");
        targetRoot.SetActive(false);
        try
        {
            var weapon = weaponObject.AddComponent<LaserWeapon>();
            var registry = weaponObject.AddComponent<PlayerProjectileCollisionRegistry>();
            var pair = Pair;
            float2 offset = new(100f, 100f);
            pair.First += offset;
            pair.Second += offset;
            typeof(PlayerProjectileCollisionRegistry).GetProperty("SpatialPortals", Fields).SetValue(registry, pair);
            typeof(ContinuousBeamWeapon).GetField("projectileRegistry", Fields).SetValue(weapon, registry);
            typeof(Weapon).GetField("currentStats", Fields).SetValue(weapon,
                new WeaponRuntimeStats(1f, 0f, 0f, 1f, 8f, 1f, 1, 1, 0f, 0f, 1, 0f));
            weapon.transform.SetPositionAndRotation(new Vector3(95f, 100f), Quaternion.Euler(0f, 0f, -90f));
            typeof(ContinuousBeamWeapon).GetMethod("EnsureBeamRenderer", Fields).Invoke(weapon, null);
            AddLaserTarget(targetRoot.transform, new Vector2(100f, 100f));
            AddLaserTarget(targetRoot.transform, new Vector2(100f, 101.5f));
            var exitTarget = AddLaserTarget(targetRoot.transform, new Vector2(103f, 103f));
            targetRoot.SetActive(true);
            Physics2D.SyncTransforms();
            typeof(ContinuousBeamWeapon).GetMethod("RefreshBeam", Fields)
                .Invoke(weapon, new object[] { (LayerMask)~0 });
            var hit = (Enemy)typeof(ContinuousBeamWeapon).GetField("beamTarget", Fields).GetValue(weapon);
            Require(hit == exitTarget, "Player beam selects the target on the exit leg");
            var segments = weapon.GetComponentsInChildren<LineRenderer>(true);
            Require(segments.Length == 2 && math.abs(segments[0].GetPosition(1).x - 97.5f) < .001f
                && math.abs(segments[1].GetPosition(0).y - 103f) < .001f
                && segments[1].GetPosition(1).x < 103f, "Player beam renders disconnected legs and stops at the target");
        }
        finally
        {
            Object.Destroy(weaponObject);
            Object.Destroy(targetRoot);
        }
    }

    private static Enemy AddLaserTarget(Transform parent, Vector2 position)
    {
        var target = new GameObject("Beam target");
        target.transform.SetParent(parent, false);
        target.transform.position = position;
        target.AddComponent<CircleCollider2D>().radius = .1f;
        var enemy = target.AddComponent<Enemy>();
        Set(enemy, "DoHaveBuff", false);
        return enemy;
    }

    private static void RunBattleFixture(GameObject root)
    {
        using var world = new World("Portal battle lifecycle regression");
        var manager = world.EntityManager;
        using var query = manager.CreateEntityQuery(typeof(SpatialPortalPair));
        var player = root.AddComponent<PlayerController>();
        root.AddComponent<ShipSelect>();
        var playerProjectiles = root.AddComponent<PlayerProjectileCollisionRegistry>();
        var enemyProjectiles = root.AddComponent<EnemyProjectileCollisionRegistry>();
        using var spawner = EnemyProjectileEcsSpawner.CreatePerformanceWorld(world, enemyProjectiles);
        var camera = new GameObject("Test arena camera").AddComponent<Camera>();
        camera.transform.SetParent(root.transform, false);
        camera.orthographic = true;
        camera.orthographicSize = 5f;
        camera.aspect = 1.2f;
        camera.transform.position = new Vector3(0f, 0f, -10f);
        Set(player, "gameplayCamera", camera);
        Set(player, "currentShip", root.AddComponent<ParentShip>());
        using (var runtime = new BattleAnomalyRuntime(root.transform, Plan(), null, player, spawner, playerProjectiles))
        {
            runtime.Tick(.2f);
            Require(query.CalculateEntityCount() == 1 && root.transform.childCount == 2, "Battle effect registered");
            var rootEffect = root.transform.Find("Battle Anomaly Effects");
            Require(rootEffect != null && rootEffect.childCount == 2, "Two visual portals without colliders");
            foreach (Transform portal in rootEffect)
                Require(portal.GetComponent<SpriteRenderer>().enabled && portal.GetComponent<Collider2D>() == null,
                    "Portal rings do not intercept scene objects");
        }
        Require(query.CalculateEntityCount() == 0, "Portal entity removed after battle");
        var registryPortals = typeof(PlayerProjectileCollisionRegistry).GetProperty("SpatialPortals", Fields);
        Require(!((SpatialPortalPair)registryPortals.GetValue(playerProjectiles)).IsActive, "Player portals cleared");
    }

    public static string MeasureProjectiles()
    {
        const int count = 12000, steps = 100, samples = 7;
        using var world = new World("Portal projectile benchmark");
        var manager = world.EntityManager;
        var movement = world.GetOrCreateSystem<ProjectileMovementSystem>();
        var portals = world.GetOrCreateSystem<EnemyProjectilePortalSystem>();
        var archetype = manager.CreateArchetype(EnemyShotComponents);
        using var entities = new NativeArray<Entity>(count, Allocator.Temp);
        manager.CreateEntity(archetype, entities);
        var baseline = new double[samples];
        var enabled = new double[samples];
        var baselineBytes = new long[samples];
        var enabledBytes = new long[samples];
        Entity pairEntity = Entity.Null;
        for (int sample = -1; sample < samples * 2; sample++)
        {
            bool active = (sample & 1) != 0;
            if (active) manager.SetComponentData(pairEntity = manager.CreateEntity(typeof(SpatialPortalPair)), Pair);
            for (int i = 0; i < count; i++)
            {
                float x = (i % 120) * .1f - 6f;
                float y = (i / 120) * .1f - 5f;
                manager.SetComponentData(entities[i], LocalTransform.FromPosition(new float3(x, y, 0f)));
                manager.SetComponentData(entities[i], new EnemyProjectileVelocity { Value = new float2(i % 2 == 0 ? 4f : -4f, 0f) });
            }
            long start = Stopwatch.GetTimestamp();
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < steps; i++)
            {
                world.SetTime(new Unity.Core.TimeData(i / 60.0, 1f / 60f));
                movement.Update(world.Unmanaged);
                portals.Update(world.Unmanaged);
            }
            bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
            double milliseconds = (Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency / steps;
            if (active) manager.DestroyEntity(pairEntity);
            if (sample < 0) continue;
            (active ? enabled : baseline)[sample / 2] = milliseconds;
            (active ? enabledBytes : baselineBytes)[sample / 2] = bytes;
        }
        Array.Sort(baseline); Array.Sort(enabled);
        Array.Sort(baselineBytes); Array.Sort(enabledBytes);
        const int median = samples / 2;
        return FormattableString.Invariant(
            $"Spatial Portals ECS: {count} enemy projectiles, {samples} x {steps} steps per case. Median no portals {baseline[median]:F3} ms/step, portals {enabled[median]:F3} ms/step. Managed bytes per {steps} steps: {baselineBytes[median]} / {enabledBytes[median]}. Movement and portal sweep in Editor.");
    }

    public static void Benchmark() => Debug.Log(MeasureProjectiles());

    private static readonly ComponentType[] EnemyShotComponents =
    {
        typeof(LocalTransform), typeof(EnemyProjectilePreviousPosition), typeof(EnemyProjectileVelocity),
        typeof(EnemyProjectileMovement), typeof(EnemyProjectileStaticData), typeof(EnemyProjectileDamage),
        typeof(EnemyProjectileRemainingLifetime), typeof(EnemyProjectileResolution)
    };

    private static Entity Shot(EntityManager manager, float2 position, float2 velocity)
    {
        var entity = manager.CreateEntity(EnemyShotComponents);
        manager.SetComponentData(entity, LocalTransform.FromPosition(new float3(position, 0f)));
        manager.SetComponentData(entity, new EnemyProjectileVelocity { Value = velocity });
        manager.SetComponentData(entity, new EnemyProjectileDamage { Value = 12f });
        manager.SetComponentData(entity, new EnemyProjectileRemainingLifetime { Value = 7f });
        return entity;
    }

    private static EnemyProjectileCollisionTarget Target(float2 point, int id) => new()
    {
        Kind = EnemyProjectileCollisionTargetKind.PlayerShip, TargetId = id, IsCircle = 1,
        Center = point, PreviousCenter = point, Radius = .08f
    };

    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private static void Set(object instance, string field, object value) =>
        instance.GetType().GetField(field, Fields).SetValue(instance, value);

    private static object Beam(EnemyLaserRuntime runtime, int index)
        => ((IList)typeof(EnemyLaserRuntime).GetField("beams", Fields).GetValue(runtime))[index];

    private static List<EnemyLaserState> Segments(EnemyLaserRuntime runtime, string field, int index = 0)
    {
        var beam = Beam(runtime, index);
        return (List<EnemyLaserState>)beam.GetType().GetField(field, Fields).GetValue(beam);
    }

    private static void RequireSegmentPose(EntityManager manager, EnemyLaserRuntime runtime, EnemyLaserState segment)
    {
        var beam = Beam(runtime, 0);
        var entities = (List<Entity>)beam.GetType().GetField("VisualSegments", Fields).GetValue(beam);
        var position = manager.GetComponentData<LocalTransform>(entities[0]).Position.xy;
        var scale = manager.GetComponentData<PostTransformMatrix>(entities[0]).Value;
        Require(position.Equals(segment.Start) && scale.c1.y == segment.Length, "Rendered laser segment matches geometry");
    }

    private static void Require(bool condition, string description)
    {
        if (!condition) throw new InvalidOperationException("Spatial Portals: " + description);
    }
}

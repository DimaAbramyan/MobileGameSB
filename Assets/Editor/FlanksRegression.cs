using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Unity.Collections;
using Unity.Entities;
using UnityEditor;
using UnityEngine;
using Zenject;
using Object = UnityEngine.Object;

// Typed checks behind the project's existing reflection-based test assembly boundary.
public static class FlanksRegression
{
    public const string DemoPath = "Assets/Waves/Compositions/FlanksDemo.prefab";
    const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static void Check(bool value, string reason) { if (!value) throw new InvalidOperationException(reason); }
    static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, Fields).GetValue(target);
    static void Set(object target, string name, object value) => target.GetType().GetField(name, Fields).SetValue(target, value);
    static Wave Demo => AssetDatabase.LoadAssetAtPath<GameObject>(DemoPath).GetComponent<Wave>();
    static List<Enemy> Live(DirectedEnemySubWave source) => new((IEnumerable<Enemy>)Field<object>(source, "aliveEnemies"));

    public static void LayoutContract()
    {
        var composition = Demo.GetComponent<WaveComposition>();
        Check(composition.Layout.TryValidate(out string error), error);
        Check(Demo.ScheduledSubWaves.Count == 3, "Flanks schedule must contain three slots");
        var before = UnityEngine.Random.state;
        try
        {
            UnityEngine.Random.InitState(29); float expected = UnityEngine.Random.value;
            UnityEngine.Random.InitState(29);
            var seeds = new HashSet<int>();
            for (int i = 0; i < 3; i++)
            {
                Check(Demo.ScheduledSubWaves[i].StartDelay == 0, "Slots must start simultaneously");
                int seed = composition.GetSlotSeed(i);
                Check(seed == composition.GetSlotSeed(i), "Slot seed is unstable"); seeds.Add(seed);
            }
            Check(seeds.Count == 3, "Slots share an assembly seed");
            Check(UnityEngine.Random.value == expected, "Assembly consumed global Random");
            var left = composition.Layout.Slots[0];
            Check(left.ResolveTranslation(new Rect(0, 0, 10, 20)).x < 0, "Left translation is not negative");
            Check(composition.Layout.Slots[1].ResolveTranslation(new Rect(0, 0, 10, 20)) == Vector3.zero, "Center translation differs");
            Check(composition.Layout.Slots[2].ResolveTranslation(new Rect(0, 0, 10, 20)).x > 0, "Right translation is not positive");
        }
        finally { UnityEngine.Random.state = before; }
    }

    public static void RejectUnsafeCoordinatesAndReferences()
    {
        var source = Object.Instantiate(Demo.ScheduledSubWaves[0].SubWavePrefab);
        var external = new GameObject("External composition test Transform");
        var layout = ScriptableObject.CreateInstance<WaveCompositionLayout>();
        try
        {
            var w = source.GetComponent<DirectedEnemySubWave>();
            Check(w.TryValidateCompositionTranslation(out _), "Local source rejected");
            JsonUtility.FromJsonOverwrite("{\"formationCoordinateSpace\":0}", w.Formation);
            Check(!w.TryValidateCompositionTranslation(out _), "Absolute formation accepted");
            JsonUtility.FromJsonOverwrite("{\"formationCoordinateSpace\":1}", w.Formation);
            JsonUtility.FromJsonOverwrite("{\"pathCoordinateSpace\":0}", w.PhaseEntry);
            Check(!w.TryValidateCompositionTranslation(out _), "Absolute entry accepted");
            JsonUtility.FromJsonOverwrite("{\"pathCoordinateSpace\":1}", w.PhaseEntry);
            var entry = w.PhaseEntry.GetType().GetField("spawnPoint", Fields);
            entry.SetValue(w.PhaseEntry, external.transform);
            Check(!w.TryValidateCompositionTranslation(out _), "External spawn Transform accepted");
            layout.Configure(new[] { new WaveCompositionSlot("Duplicate", Demo.ScheduledSubWaves[0].SubWavePrefab, Vector2.zero),
                new WaveCompositionSlot("Duplicate", Demo.ScheduledSubWaves[0].SubWavePrefab, Vector2.zero) });
            Check(!layout.TryValidate(out _), "Duplicate slot ids accepted");
            layout.Configure(new[] { new WaveCompositionSlot("Missing", null, Vector2.zero) });
            Check(!layout.TryValidate(out _), "Missing source accepted");
            layout.Configure(new[] { new WaveCompositionSlot("Invalid", Demo.ScheduledSubWaves[0].SubWavePrefab, new Vector2(float.NaN, 0)) });
            Check(!layout.TryValidate(out _), "NaN placement accepted");
        }
        finally { Object.DestroyImmediate(source); Object.DestroyImmediate(external); Object.DestroyImmediate(layout); }
    }

    static void Seek(WavePreviewPlayer player, float time)
    {
        player.Seek(time);
        for (int i = 0; i < 2000 && player.IsSeeking; i++) player.Update(0, 100);
        Check(!player.IsSeeking && Mathf.Abs(player.CurrentTime - time) < .04f, "Preview seek did not converge");
    }
    public static object PreviewTransportAndImmutableSources()
    {
        var hashes = new Dictionary<string, string>();
        foreach (var cue in Demo.ScheduledSubWaves)
        {
            string path = AssetDatabase.GetAssetPath(cue.SubWavePrefab);
            hashes[path] = File.ReadAllText(path);
        }
        using var player = new WavePreviewPlayer(Demo, 16f, new Vector3(0, -3, 0));
        player.SnapshotInterval = 1;
        player.Play(); Seek(player, 8);
        Check(player.Simulation.ActiveCueCount == 3 && player.Simulation.UnsupportedCueCount == 0, "Three preview cues did not start");
        var projectilesByCue = new int[3];
        foreach (var e in player.Events)
            if (e.Kind == WavePreviewEventKind.ProjectileSpawn && e.Cue >= 0) projectilesByCue[e.Cue] += e.Count;
        for (int i = 0; i < 3; i++) Check(projectilesByCue[i] > 0, "Source " + i + " did not actually shoot in Preview");
        var composition = Demo.GetComponent<WaveComposition>();
        Check(composition.TryResolve(WavePreviewGameplayCamera.GameplayCamera, Demo.transform.position.z, out var offsets, out var error, Demo.transform), error);
        for (int i = 0; i < 3; i++)
        {
            var source = Demo.ScheduledSubWaves[i].SubWavePrefab.GetComponent<DirectedEnemySubWave>();
            Vector3 original = source.GetSimulationFormationPosition(0, Demo.transform);
            Vector3 placed = source.GetSimulationFormationPosition(0, player.Simulation.GetPreviewParent(i));
            Check(Vector3.Distance(placed - original, offsets[i]) < .001f, "Preview translation differs from runtime placement");
            float centerX = 0;
            for (int enemy = 0; enemy < source.GetSimulationEnemyCount(); enemy++)
                centerX += source.GetSimulationFormationPosition(enemy, player.Simulation.GetPreviewParent(i)).x;
            centerX /= source.GetSimulationEnemyCount();
            if (i == 0) Check(centerX < -.5f, "Left formation is outside its slot");
            if (i == 1) Check(Mathf.Abs(centerX) < .001f, "Center formation is not centered");
            if (i == 2) Check(centerX > .5f, "Right formation is outside its slot");
        }
        Check(player.SnapshotCount > 0, "No preview snapshots");
        Seek(player, 3); Seek(player, 6);
        Check(player.RestoredSnapshots > 0, "Backward seek did not restore a snapshot");
        player.MaxSpeed = true; player.Play(); player.Update(.5, 100);
        player.Stop(); Check(player.Simulation == null, "Stop retained preview objects");
        player.Play(); Seek(player, 8);
        foreach (var pair in hashes) Check(File.ReadAllText(pair.Key) == pair.Value, "Source prefab changed: " + pair.Key);
        return new { projectilesByCue, snapshots = player.SnapshotCount, enemies = player.Simulation.EnemyCount,
            projectiles = player.Simulation.ProjectileCount, bounds = offsets };
    }
    public static void OrdinaryPreviewStillWorks()
    {
        var wave = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Waves/2/2_3_extrime.prefab").GetComponent<Wave>();
        using var player = new WavePreviewPlayer(wave, 10, new Vector3(0, -3, 0));
        player.Play(); Seek(player, 6); Check(player.Simulation.CueCount > 0, "Ordinary Wave has no cues");
        Seek(player, 2); player.Stop(); player.Play(); Seek(player, 3);
    }

    public static void OriginPoliciesAndBounds()
    {
        var origin = new EnemyEmissionOriginSettings();
        var bounds = new Rect(-3, -5, 6, 10);
        Vector3 enemy = new(1, 2), moved = new(3, 2), player = new(-1, -3);
        Check(origin.Resolve(moved, player, bounds).x - origin.Resolve(enemy, player, bounds).x == 2,
            "Relative origin did not move with its enemy");
        origin.X.Configure(EnemyEmissionOriginSource.World, .75f);
        Check(origin.Resolve(moved, player, bounds) == origin.Resolve(enemy, player, bounds), "Absolute World origin was translated");
        origin.X.Configure(EnemyEmissionOriginSource.World, .75f, EnemyEmissionOriginReferenceMode.Boundary);
        Check(origin.Resolve(moved, player, bounds).x == bounds.xMin + .75f, "Border origin no longer uses gameplay bounds");
        origin.X.Configure(EnemyEmissionOriginSource.Player, .25f);
        Check(origin.Resolve(moved, player, bounds).x == player.x + .25f, "Player origin was translated");
        var host = new GameObject("Flanks translated camera");
        var root = new GameObject("Flanks translated parent");
        try
        {
            var camera = host.AddComponent<Camera>(); camera.orthographic = true; camera.orthographicSize = 5;
            camera.aspect = .5f; host.transform.position = new Vector3(7, 0, -10);
            var composition = root.AddComponent<WaveComposition>(); composition.Configure(Demo.GetComponent<WaveComposition>().Layout, 44);
            Check(composition.TryResolve(camera, 0, out var offsets, out var error, root.transform), error);
            for (int i = 0; i < 3; i++)
            {
                var source = composition.Layout.Slots[i].SubWave.GetComponent<DirectedEnemySubWave>();
                float center = 0;
                for (int j = 0; j < source.GetSimulationEnemyCount(); j++) center += source.GetSimulationFormationPosition(j, root.transform).x;
                center /= source.GetSimulationEnemyCount();
                Check(Mathf.Abs(center + offsets[i].x - (7 + (i - 1) * 1.5f)) < .001f,
                    "Slot does not follow camera center and width");
            }
        }
        finally { Object.DestroyImmediate(host); Object.DestroyImmediate(root); }
    }

    internal sealed class RuntimeFixture : IDisposable
    {
        public readonly World world = new("Flanks regression", WorldFlags.Game);
        readonly World previousWorld = World.DefaultGameObjectInjectionWorld;
        readonly List<GameObject> roots = new();
        public readonly DiContainer container = new();
        public readonly EnemyManager enemies = new();
        public readonly EnemyProjectileEcsSpawner spawner;
        public readonly EnemyProjectileCollisionRegistry registry;
        public readonly WaveCompositionLayout layout;
        public Wave wave;
        readonly float previousTimeScale = Time.timeScale;
        readonly UnityEngine.Random.State previousRandom = UnityEngine.Random.state;
        public GameObject Go(string name)
        { var go = new GameObject(name); go.SetActive(false); roots.Add(go); return go; }
        public RuntimeFixture(bool duplicate = false, bool detached = false)
        {
            World.DefaultGameObjectInjectionWorld = world; Time.timeScale = 3;
            var cameraGo = Go("Flanks gameplay camera"); cameraGo.tag = "MainCamera";
            var camera = cameraGo.AddComponent<Camera>(); camera.orthographic = true; camera.orthographicSize = 5;
            camera.aspect = 9f / 16f; cameraGo.transform.position = new Vector3(0, 0, -10); cameraGo.SetActive(true);
            var playerGo = Go("Flanks test player"); playerGo.AddComponent<Rigidbody2D>().gravityScale = 0;
            var player = playerGo.AddComponent<PlayerController>(); player.enabled = false;
            Set(player, "gameplayCamera", camera);
            registry = Go("Flanks test registry").AddComponent<EnemyProjectileCollisionRegistry>();
            registry.BindPerformanceWorld(world, player);
            spawner = EnemyProjectileEcsSpawner.CreatePerformanceWorld(world, registry);
            container.Bind<EnemyManager>().FromInstance(enemies);
            container.Bind<PlayerController>().FromInstance(player);
            container.Bind<EnemyProjectileCollisionRegistry>().FromInstance(registry);
            container.Bind<EnemyProjectileEcsSpawner>().FromInstance(spawner);
            layout = ScriptableObject.CreateInstance<WaveCompositionLayout>();
            var slots = new List<WaveCompositionSlot>();
            for (int i = 0; i < 3; i++)
            {
                var source = Demo.ScheduledSubWaves[duplicate ? 0 : i].SubWavePrefab;
                if (detached)
                {
                    source = Object.Instantiate(source); roots.Add(source); source.SetActive(false);
                    source.GetComponent<DirectedEnemySubWave>().Formation.GetType().GetField("parentEnemiesToSubWave", Fields)
                        .SetValue(source.GetComponent<DirectedEnemySubWave>().Formation, false);
                }
                slots.Add(new WaveCompositionSlot(new[] { "Left", "Center", "Right" }[i], source, new Vector2((i - 1) * .3f, 0)));
            }
            layout.Configure(slots);
        }
        public void Start(WaveBlueprintPlan plan = null)
        {
            var host = Object.Instantiate(Demo.gameObject); roots.Add(host); wave = host.GetComponent<Wave>();
            if (plan == null) host.GetComponent<WaveComposition>().Configure(layout, 314159);
            else host.GetComponent<WaveComposition>().Configure(plan);
            Set(wave, "container", container); Set(wave, "projectileSpawner", spawner);
            Set(wave, "playerController", container.Resolve<PlayerController>());
            var state = UnityEngine.Random.state;
            Check(wave.Prepare(null), "Runtime Wave preparation failed");
            Check(JsonUtility.ToJson(UnityEngine.Random.state) == JsonUtility.ToJson(state), "Prepare consumed global Random");
            wave.Begin();
        }
        public int ProjectileCount
        {
            get { using var query = world.EntityManager.CreateEntityQuery(typeof(EnemyProjectileCompositionOwner)); return query.CalculateEntityCount(); }
        }
        public void Dispose()
        {
            if (wave != null) Object.DestroyImmediate(wave.gameObject);
            for (int i = roots.Count - 1; i >= 0; i--) if (roots[i] != null) Object.DestroyImmediate(roots[i]);
            spawner.Dispose(); Object.DestroyImmediate(layout);
            World.DefaultGameObjectInjectionWorld = previousWorld;
            world.Dispose(); Time.timeScale = previousTimeScale; UnityEngine.Random.state = previousRandom;
        }
    }

    public static IEnumerator ConcurrentStopAndRestart()
    {
        using var f = new RuntimeFixture();
        var sentinel = f.world.EntityManager.CreateEntity(typeof(EnemyProjectileStaticData));
        for (int run = 0; run < 2; run++)
        {
            f.Start();
            var children = f.wave.GetComponentsInChildren<DirectedEnemySubWave>(true);
            Check(children.Length == 3, "Three independent runtime instances required");
            for (int i = 0; i < 3; i++) Check(children[i].HasActivated, "Slots did not activate in the same frame");
            Check(!ReferenceEquals(Field<object>(children[0], "aliveEnemies"), Field<object>(children[1], "aliveEnemies")), "Mutable tracker shared");
            yield return new WaitForSeconds(8);
            Check(f.ProjectileCount > 0, "Real attacks produced no owned projectiles");
            foreach (var child in children)
            {
                Check(Live(child).Count > 0, "Source did not spawn");
                var enemy = Live(child)[0];
                var injected = Field<EnemyProjectileEcsSpawner>(enemy.GetComponent<SimpleEnemyAttackExecutor>(), "projectileSpawner");
                Check(!ReferenceEquals(injected, f.spawner), "Scoped spawner was not injected through the subwave factory");
            }
            f.wave.StopComposition(); yield return null; yield return null;
            Check(f.ProjectileCount == 0 && f.enemies.enemyList.Count == 0, "Stop leaked owned enemies/projectiles");
            Check(f.world.EntityManager.Exists(sentinel), "Composition cleared unrelated projectiles");
        }
    }
    public static IEnumerator DuplicateSourceAndCompletion()
    {
        using var f = new RuntimeFixture(true);
        f.Start(); yield return new WaitForSeconds(7);
        var children = f.wave.GetComponentsInChildren<DirectedEnemySubWave>();
        var notify = typeof(InfoAboutSubWave).GetMethod("NotifySubWaveCleared", Fields);
        notify.Invoke(children[0], null); notify.Invoke(children[0], null);
        Check(Field<int>(f.wave, "subWavesLeft") == 2, "Duplicate completion finished another slot");
        for (int i = 0; i < 3; i++)
        {
            foreach (var enemy in Live(children[i]))
            { enemy.isDead = true; f.enemies.NotifyEnemyDestroyed(enemy); }
            if (i < 2) Check(f.wave != null && Field<int>(f.wave, "subWavesLeft") > 0, "Premature composition completion");
        }
        yield return null; yield return null;
        Check(f.wave == null && f.ProjectileCount == 0, "Completed composition did not clean up");
    }
    public static IEnumerator DetachedEnemiesAreOwned()
    {
        using var f = new RuntimeFixture(true, true);
        f.Start(); yield return new WaitForSeconds(3);
        f.wave.StopComposition(); yield return null; yield return null;
        Check(f.enemies.enemyList.Count == 0 && f.ProjectileCount == 0, "Detached enemies escaped composition cleanup");
    }

    public static void ScopedChildrenLasersAndBurstCleanup()
    {
        using var f = new RuntimeFixture();
        using var scope = f.spawner.CreateCompositionScope(101);
        using var other = f.spawner.CreateCompositionScope(102);
        var bullet = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefub/Enemy Projectiles/Bullet.prefab").GetComponent<EnemyBullet>();
        var burst = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefub/Enemy Projectiles/BurstAtPointEnemyProjectile.prefab").GetComponent<EnemyBullet>();
        EnemyProjectileSpawnRequest Request(EnemyBullet prefab, EnemyChildAttackSettings child = null, EnemyLaserSettings laser = null)
            => new(prefab, Vector3.zero, Vector3.down, 1, 1, EnemyProjectileSpeedBehavior.None, 0, null,
                EnemyProjectileSizeBehavior.Default, 0, 1, null, 1, childAttack: child,
                childPrefabs: new EnemyProjectilePrefabSet(bullet), laser: laser);
        Check(other.TrySpawnBatch(new[] { Request(bullet) }), "Unrelated scope failed to spawn");
        var childSettings = new EnemyChildAttackSettings(); Set(childSettings, "triggerValue", 0f);
        Check(scope.TrySpawnBatch(new[] { Request(bullet, childSettings) }), "Child parent failed to spawn");
        long before = scope.PerformanceSpawnedCount;
        f.world.SetTime(new Unity.Core.TimeData(1, .1f));
        scope.UpdateChildAttacks(1, .1f, new Vector3(0, -3));
        Check(scope.PerformanceSpawnedCount > before && scope.PerformanceHighestChildGeneration > 0,
            "Child Attack did not actually emit a descendant");
        Check(scope.TrySpawnBatch(new[] { Request(null, laser: new EnemyLaserSettings()) }), "Laser failed to spawn");
        Check(scope.ActiveLasers > 0, "Laser has no runtime beam");
        Check(scope.TrySpawnBatch(new[] { Request(burst) }), "Burst At Point parent failed to spawn");
        var manager = f.world.EntityManager;
        using (var query = manager.CreateEntityQuery(typeof(EnemyProjectileBurstAtPoint)))
        using (var entities = query.ToEntityArray(Allocator.Temp))
            foreach (var entity in entities)
            {
                var data = manager.GetComponentData<EnemyProjectileBurstAtPoint>(entity);
                var pose = manager.GetComponentData<Unity.Transforms.LocalTransform>(entity);
                pose.Position = new Unity.Mathematics.float3(data.TargetPosition, 0);
                manager.SetComponentData(entity, pose);
            }
        f.world.GetOrCreateSystem<ProjectileBurstAtPointSystem>().Update(f.world.Unmanaged);
        var registryEntity = Field<Entity>(f.registry, "registryEntity");
        var requests = manager.GetBuffer<EnemyProjectileBurstSpawnRequest>(registryEntity);
        Check(requests.Length > 0 && requests[0].CompositionOwner == 101, "Burst request lost its composition owner");
        before = scope.PerformanceSpawnedCount;
        typeof(EnemyProjectileCollisionRegistry).GetMethod("ResolveBurstSpawnRequests", Fields).Invoke(f.registry, null);
        Check(scope.PerformanceSpawnedCount > before, "Burst descendants were not routed through their owning spawner");
        scope.Dispose();
        Check(scope.ActiveLasers == 0 && scope.ActiveChildAttackParents == 0, "Scope retained managed Laser/Child Attack state");
        using var owned = manager.CreateEntityQuery(typeof(EnemyProjectileCompositionOwner));
        using var remaining = owned.ToEntityArray(Allocator.Temp);
        Check(remaining.Length == 1 && manager.GetComponentData<EnemyProjectileCompositionOwner>(remaining[0]).Id == 102,
            "Scoped cleanup leaked its own objects or removed another scope");
    }
}

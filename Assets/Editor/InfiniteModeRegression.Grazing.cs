using System;
using System.Linq;
using TMPro;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

public static partial class InfiniteModeRegression
{
    public static void GrazingShipBonusesHudAndCheckpoint()
    {
        using var preview = new GrazingPreview();
        using var b = new BuffFixture(withRegeneration: true, createGameObject: preview.Create);
        LevelLoader.SelectLevel(b.f.config.environment);
        var first = b.ships[0];
        var second = b.ships[1];
        var firstHitbox = first.gameObject.AddComponent<CircleCollider2D>();
        firstHitbox.radius = .1f;
        var secondHitbox = second.gameObject.AddComponent<CircleCollider2D>();
        secondHitbox.radius = .15f;
        second.transform.localPosition = new Vector3(.5f, 0f, 0f);
        var label = b.f.Go("GrazingCount").AddComponent<TextMeshPro>();
        var shader = Shader.Find("Sprites/Default");
        Check(shader != null, "Default outline shader is missing");
        var material = new Material(shader);
        b.f.objects.Add(material);
        var outline = b.f.Go("Grazing Outline");
        outline.transform.SetParent(b.player.transform, false);
        outline.SetActive(true);
        var line = outline.AddComponent<LineRenderer>();
        line.sharedMaterial = material;
        Set(b.player, "grazingOutline", line);
        Call("BeginGrazing", true);
        Verify(0);
        b.abilities[0].TryActivate(first);
        for (int i = 0; i < 10; i++) Check(Award(first), "Active ship did not graze");
        Verify(10);
        Near(b.abilities[0].CooldownRemaining, 10f / 1.1f, "Existing ability recovery progress was lost");
        Check(!Award(second), "Inactive ship grazed");
        b.select.SwitchShip();
        Check(b.player.CurrentShip == second, "Ship switch failed");
        for (int i = 0; i < 10; i++) Check(Award(second), "Second ship did not graze");
        Verify(20);

        var health = first.GetComponent<HealthRegeneration>();
        var shield = second.GetComponent<ShieldRegeneration>();
        Near((float)typeof(HealthRegeneration).GetProperty("RecoveryInterval", Fields).GetValue(health), .3f, "Hull delay changed");
        Near((float)typeof(ShieldRegeneration).GetProperty("RecoveryInterval", Fields).GetValue(shield), .3f, "Shield delay changed");
        Set(health, "recoveryInProgress", true);
        Set(shield, "recoveryInProgress", true);
        Near((float)typeof(HealthRegeneration).GetProperty("RecoveryInterval", Fields).GetValue(health), .25f, "Hull tick did not speed up");
        Near((float)typeof(ShieldRegeneration).GetProperty("RecoveryInterval", Fields).GetValue(shield), .25f, "Shield tick did not speed up");

        Physics2D.SyncTransforms();
        VerifyContour(secondHitbox);
        b.player.GrazingRadius = .27f;
        VerifyContour(secondHitbox);
        b.select.SwitchShip();
        Physics2D.SyncTransforms();
        VerifyContour(firstHitbox);
        Set(b.player, "showGrazingOutline", false);
        Call("LateUpdate");
        Check(!b.player.GetComponentInChildren<LineRenderer>(true).enabled, "Outline disable did not take effect");

        var before = b.player.CaptureRunState();
        float scale = Time.timeScale;
        try
        {
            Time.timeScale = 0f;
            Check(!Award(first), "Paused ship grazed");
            Call("LateUpdate");
            Check(before.grazingRemaining.SequenceEqual(b.player.CaptureRunState().grazingRemaining), "Pause changed stack lifetimes");
        }
        finally { Time.timeScale = scale; }

        first.SetDamageInvulnerableForSeconds(2f);
        Check(!Award(first), "Invulnerable ship grazed");
        Set(first, "damageInvulnerableUntil", -1f);
        first.EnterIntangibleState();
        Check(!Award(first), "Intangible ship grazed");
        first.ExitIntangibleState();
        var level = b.f.config.environment;
        var definition = b.f.Asset<LevelDefinitionConfig>();
        Set(definition, "normal", level);
        Set(b.f.levels, "levelDefinitions", new[] { definition });
        var snapshot = b.Snapshot();
        snapshot.mode = BattleMode.Classic;
        snapshot.infinite = null;
        snapshot.levelId = level.Id;
        snapshot.difficulty = level.Difficulty;
        snapshot.waveName = level.Waves[0].name;
        snapshot.player = before;
        Check(b.f.checkpoint.Capture(snapshot) && b.f.checkpoint.TryPrepareContinue(), "Classic Wave Checkpoint did not persist");
        Call("EndGrazing");
        Verify(0);
        Call("BeginGrazing", true);
        Check(b.player.RestoreRunState(b.f.checkpoint.PendingResume.player), "Grazing restore rejected");
        Verify(20);
        Near(b.abilities[0].CooldownRemaining, before.ships[0].ability.cooldown, "Restore rescaled recovery twice");
        Check(b.player.CaptureRunState().grazingRemaining.SequenceEqual(before.grazingRemaining), "Restore changed individual timers");
        Call("EndGrazing");
        Verify(0);
        Call("BeginGrazing", false);
        Check(!Award(first) && !label.enabled, "An opt-out battle showed or granted Grazing");

        object Call(string name, params object[] arguments) => typeof(PlayerController).GetMethod(name, Fields).Invoke(b.player, arguments);
        bool Award(ParentShip ship) => (bool)Call("TryAwardGrazing", ship);
        void Verify(int points)
        {
            Check(b.player.GrazingCount == points && label.text == points.ToString(), "GrazingCount UI drifted");
            float factor = 1f + points * .01f;
            foreach (var ship in b.ships)
            {
                Near((float)typeof(ParentShip).GetProperty("RunWeaponDamageMultiplier", Fields).GetValue(ship), factor, "Weapon multiplier");
                Near(ship.RunAbilityCooldownMultiplier, 1f / factor, "Ability multiplier");
                Near(ship.RunHullRegenerationMultiplier, factor, "Hull multiplier");
                Near(ship.RunShieldRegenerationMultiplier, factor, "Shield multiplier");
            }
        }
        void VerifyContour(CircleCollider2D hitbox)
        {
            Call("LateUpdate");
            Check(line.enabled, "Outline was not visible");
            Near(Vector2.Distance(line.GetPosition(0), hitbox.bounds.center), hitbox.bounds.extents.x + b.player.GrazingRadius, "Outline radius");
            Near(Vector2.Distance((line.GetPosition(0) + line.GetPosition(32)) * .5f, hitbox.bounds.center), 0f, "Outline did not follow the ship");
        }
    }

    public static void GrazingIndependentLifetimes()
    {
        var type = typeof(PlayerController).Assembly.GetType("GrazingPointWindow", true);
        var window = Activator.CreateInstance(type, nonPublic: true);
        void Add(double now) => type.GetMethod("Add").Invoke(window, new object[] { now, 2f, 2 });
        void Tick(double now) => type.GetMethod("Tick").Invoke(window, new object[] { now, 2 });
        int Count() => (int)type.GetProperty("Count").GetValue(window);
        Add(0d); Add(.5d); Add(1d);
        Tick(2d);
        Check(Count() == 2, "Capacity did not replace the oldest point");
        Tick(2.5d);
        Check(Count() == 1, "Later point refreshed an existing timer");
        Tick(3d);
        Check(Count() == 0, "Last point did not expire");
    }

    public static void GrazingGameObjectSweep()
    {
        using var preview = new GrazingPreview();
        using var b = new BuffFixture(createGameObject: preview.Create);
        var controllerType = typeof(PlayerController);
        controllerType.GetMethod("BeginGrazing", Fields).Invoke(b.player, new object[] { true });
        var player = b.player.CurrentShip;
        var hitbox = player.gameObject.AddComponent<CircleCollider2D>();
        hitbox.radius = .1f;
        var registry = b.f.Go("Grazing registry").AddComponent<EnemyProjectileCollisionRegistry>();
        Set(registry, "playerController", b.player);
        Physics2D.SyncTransforms();
        var near = Bullet(hitbox.bounds.extents.x + .06f + b.player.GrazingRadius * .5f, .06f);
        Sweep(near); Sweep(near);
        Check(b.player.GrazingCount == 1, "GameObject sweep missed or counted the projectile twice");
        Sweep(Bullet(0f, .06f));
        Check(b.player.GrazingCount == 1, "Swept hit counted as a graze");
        b.player.GrazingRadius = .02f;
        Sweep(Bullet(hitbox.bounds.extents.x + .1f, .06f));
        Check(b.player.GrazingCount == 1, "Smaller Inspector radius did not affect detection");
        b.player.GrazingRadius = .15f;
        Sweep(Bullet(hitbox.bounds.extents.x + .1f, .06f));
        Check(b.player.GrazingCount == 2, "Larger Inspector radius did not affect detection");
        Sweep(Bullet(hitbox.bounds.extents.x + .08f, .025f, capsule: true));
        Check(b.player.GrazingCount == 3, "Legacy capsule used its bounding-circle radius instead of its width");

        EnemyBullet Bullet(float offset, float radius, bool capsule = false)
        {
            var go = b.f.Go("Legacy grazing projectile");
            go.transform.position = hitbox.bounds.center + new Vector3(-2f, offset, 0f);
            if (capsule)
            {
                var shape = go.AddComponent<CapsuleCollider2D>();
                shape.direction = CapsuleDirection2D.Horizontal;
                shape.size = new Vector2(.5f, radius * 2f);
            }
            else go.AddComponent<CircleCollider2D>().radius = radius;
            var bullet = go.AddComponent<EnemyBullet>();
            Set(bullet, "projectileCollisionRegistry", registry);
            go.SetActive(true);
            Physics2D.SyncTransforms();
            return bullet;
        }
        void Sweep(EnemyBullet bullet) => typeof(EnemyProjectile).GetMethod("CheckGrazing", Fields)
            .Invoke(bullet, new object[] { new Vector2(4f, 0f) });
    }

    private sealed class GrazingPreview : IDisposable
    {
        private readonly Scene scene;
        private readonly GameObject template;
        public GrazingPreview()
        {
            const string path = "Assets/Prefub/Crafting/CraftWeaponSlotAnchor.prefab";
            template = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var stage = PrefabStageUtility.GetCurrentPrefabStage();
            Check(template != null && !EditorUtility.IsDirty(template)
                && !(stage != null && stage.scene.isDirty), "Unsaved prefab changes prevent the Grazing preview checks.");
            scene = EditorSceneManager.NewPreviewScene();
        }

        public GameObject Create(string name)
        {
            var instance = UnityEngine.Object.Instantiate(template, new InstantiateParameters { scene = scene });
            instance.name = name;
            return instance;
        }

        public void Dispose() => EditorSceneManager.ClosePreviewScene(scene);
    }

    public static void GrazingEcsSweepAndDensity()
    {
        using var world = new World("Grazing collision regression");
        var manager = world.EntityManager;
        var registry = manager.CreateEntity(typeof(EnemyProjectileCollisionRegistryTag));
        manager.AddBuffer<EnemyProjectileResolutionEvent>(registry);
        manager.AddBuffer<EnemyProjectileCollisionTarget>(registry);
        var player = new EnemyProjectileCollisionTarget
        {
            TargetId = 7, Kind = EnemyProjectileCollisionTargetKind.PlayerShip,
            IsCircle = 1, Radius = .1f, GrazingPadding = .16f, GrazingEligible = 1
        };
        manager.GetBuffer<EnemyProjectileCollisionTarget>(registry).Add(player);
        var archetype = manager.CreateArchetype(typeof(EnemyProjectileResolution), typeof(EnemyProjectilePreviousPosition),
            typeof(EnemyProjectileStaticData), typeof(EnemyProjectileDamage), typeof(LocalTransform), typeof(EnemyProjectilePlayerContact));
        var system = world.GetOrCreateSystem<ProjectilePlayerCollisionSystem>();
        var fragile = manager.CreateEntity(archetype);
        var persistent = manager.CreateEntity(archetype);
        var hit = manager.CreateEntity(archetype);
        Configure(fragile, .24f, EnemyProjectileCharacteristic.Fragile);
        Configure(persistent, .24f, EnemyProjectileCharacteristic.Indestructible);
        Configure(hit, 0f, EnemyProjectileCharacteristic.Fragile);
        system.Update(world.Unmanaged);
        Check(EventCount() == 2, "ECS one-step near-misses did not graze");
        Check(manager.GetComponentData<EnemyProjectileResolution>(hit).Kind == EnemyProjectileResolutionKind.HitPlayer, "Existing hit behavior changed");
        manager.GetBuffer<EnemyProjectileResolutionEvent>(registry).Clear();
        player.TargetId++;
        SetTarget();
        system.Update(world.Unmanaged);
        Check(EventCount() == 0, "ECS projectile was counted a second time after switching");
        manager.DestroyEntity(fragile);
        manager.DestroyEntity(persistent);
        manager.DestroyEntity(hit);

        var slowHit = manager.CreateEntity(archetype);
        Configure(slowHit, 0f, EnemyProjectileCharacteristic.Indestructible);
        Move(slowHit, -2f, -.22f, 0f);
        system.Update(world.Unmanaged);
        Check(EventCount() == 0, "Approaching projectile scored before finishing its pass");
        Move(slowHit, -.22f, 0f, 0f);
        system.Update(world.Unmanaged);
        Move(slowHit, 0f, 2f, 0f);
        system.Update(world.Unmanaged);
        Check(EventCount() == 0, "Persistent projectile grazed on its way out of a collision");
        manager.DestroyEntity(slowHit);
        manager.GetBuffer<EnemyProjectileResolutionEvent>(registry).Clear();

        using var density = new NativeArray<Entity>(10000, Allocator.Temp);
        manager.CreateEntity(archetype, density);
        foreach (var entity in density) Configure(entity, 2f, EnemyProjectileCharacteristic.Fragile);
        double baseline = Measure(0f);
        double enabled = Measure(.16f);
        Check(EventCount() == 0 && enabled < 1000d, "Dense off-target projectiles caused false grazing or did not finish");
        for (int i = 0; i < density.Length; i += 10) Configure(density[i], .24f, EnemyProjectileCharacteristic.Fragile);
        var denseWatch = System.Diagnostics.Stopwatch.StartNew();
        system.Update(world.Unmanaged);
        double dense = denseWatch.Elapsed.TotalMilliseconds;
        Check(EventCount() == 1000, "Dense near-miss sweep dropped or duplicated events");
        Debug.Log($"Grazing ECS, 10000 projectiles: baseline {baseline:0.###} ms/step, grazing {enabled:0.###} ms/step, 1000 near-misses {dense:0.###} ms");

        double Measure(float padding)
        {
            player.GrazingPadding = padding;
            SetTarget();
            for (int i = 0; i < 5; i++) system.Update(world.Unmanaged);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 25; i++) system.Update(world.Unmanaged);
            return watch.Elapsed.TotalMilliseconds / 25d;
        }
        void SetTarget()
        {
            var targets = manager.GetBuffer<EnemyProjectileCollisionTarget>(registry);
            targets[0] = player;
        }
        int EventCount()
        {
            int result = 0;
            foreach (var entry in manager.GetBuffer<EnemyProjectileResolutionEvent>(registry))
                if (entry.Kind == EnemyProjectileResolutionKind.Grazed) result++;
            return result;
        }
        void Configure(Entity entity, float y, EnemyProjectileCharacteristic characteristic)
        {
            Move(entity, -2f, 2f, y);
            manager.SetComponentData(entity, new EnemyProjectileStaticData { Radius = .07f, Characteristic = characteristic });
        }
        void Move(Entity entity, float from, float to, float y)
        {
            manager.SetComponentData(entity, new EnemyProjectilePreviousPosition { Value = new float2(from, y) });
            manager.SetComponentData(entity, LocalTransform.FromPosition(new float3(to, y, 0f)));
        }
    }
}

using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static partial class InfiniteModeRegression
{
    private static BattleAnomalyPlan ProjectileProtectionPlan(bool withRicochet)
    {
        var catalog = AssetDatabase.LoadAssetAtPath<BattleAnomalyCatalog>(BattleAnomalyEditorTools.CatalogPath);
        var preset = Array.Find(catalog.testPresets, item => item.label
            == (withRicochet ? "Indestructible Projectiles + Ricochet" : "Indestructible Projectiles"));
        Check(preset != null, "Missing projectile protection preset");
        return BattleAnomalyPlan.Create(2048, preset.definitions);
    }

    public static void ProjectileProtectionBattle()
    {
        using var fixture = new BuffFixture();
        var root = fixture.f.Go("Projectile anomaly registry");
        var registry = root.AddComponent<EnemyProjectileCollisionRegistry>();
        using var world = new World("Projectile anomaly runtime");
        using var spawner = EnemyProjectileEcsSpawner.CreatePerformanceWorld(world, registry);
        var bulletObject = fixture.f.Go("Legacy enemy bullet");
        var renderer = bulletObject.AddComponent<SpriteRenderer>();
        var bullet = bulletObject.AddComponent<EnemyBullet>();
        bulletObject.SetActive(true);
        typeof(EnemyProjectile).GetMethod("BindProjectileRegistry", Fields).Invoke(bullet, new object[] { registry });

        var plan = ProjectileProtectionPlan(false);
        plan.Find(BattleAnomalyKind.IndestructibleProjectiles).playerProjectileDamageMultiplier = 1.25f;
        var snapshot = JsonUtility.FromJson<BattleAnomalySnapshot>(JsonUtility.ToJson(new BattleAnomalySimulation(plan).Capture()));
        Check(snapshot.IsValid(), "Invalid anomaly checkpoint");
        using (new BattleAnomalyRuntime(root.transform, snapshot.plan, snapshot, fixture.player, spawner, null))
        {
            Check(!bullet.TryDestroyByAbility() && !bullet.TryDestroyByAbility(true), "Legacy purge bypassed protection");
            Check(renderer.color == EnemyProjectileCharacteristics.AnomalyProtectedColour, "Legacy protection tint missing");
            fixture.Grant("kinetic-damage");
            var shot = root.AddComponent<Projectile>();
            var damageManager = new DealDamageManager();
            var entityDamage = typeof(PlayerProjectileCollisionRegistry).GetMethod("GetProjectileDamage",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            foreach (var ship in fixture.ships)
            {
                Check(fixture.player.CurrentShip == ship, "Test ship switch");
                shot.Awake();
                foreach (EnemyDamageType type in Enum.GetValues(typeof(EnemyDamageType)))
                {
                    shot.Init(new ProjectileParams { damage = 8f, direction = Vector3.up },
                        new ProjectileRuntimeConfig { damageType = type }, ship);
                    var target = new AnomalyDamageProbe();
                    float baseline = damageManager.ModifyOutgoingDamage(ship, type, 8f);
                    damageManager.DealDamage(target, ship, 8f, type);
                    Near(target.Damage, baseline, "Non-projectile damage was boosted");
                    damageManager.DealDamage(target, shot);
                    Near(target.Damage, baseline * 1.25f, "Legacy projectile damage");
                    var resolution = new PlayerProjectileResolutionEvent { Damage = 8f, DamageType = type };
                    Near((float)entityDamage.Invoke(null, new object[] { resolution, ship }), 10f, "ECS projectile damage");
                    resolution.IsContactAttack = 1;
                    Near((float)entityDamage.Invoke(null, new object[] { resolution, ship }), 8f, "ECS contact attack was boosted");
                    Near(shot.GetDamage(), 8f, "Raw projectile damage was changed");
                }
                fixture.select.SwitchShip();
            }
        }
        foreach (var ship in fixture.ships)
            Near((float)typeof(ParentShip).GetProperty("AnomalyProjectileDamageMultiplier", Fields).GetValue(ship),
                1f, "Team retained projectile damage multiplier");
        Check(renderer.color == Color.white, "End of battle retained visual tint");
        // Native lifecycle stays separate from protection on both runtime and Preview.
        Check(bulletObject.activeSelf, "Disposing the anomaly consumed a legacy projectile");
    }

    private sealed class AnomalyDamageProbe : iDamagable
    {
        public float Damage { get; private set; }
        public void TakeDamage(float damage) => Damage = damage;
        public void Dying() { }
    }

    public static void ProjectileProtectionEcs()
    {
        var plan = ProjectileProtectionPlan(true);
        var ricochet = plan.Find(BattleAnomalyKind.Ricochet).ricochet;
        ricochet.probability = 1f;
        ricochet.projectileTypes = RicochetProjectileTypes.Fragile;

        using var preview = new EnemyProjectilePreviewWorld();
        preview.ConfigureAnomalies(plan, new BattleAnomalySimulation(plan));
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Prefub/Enemy Projectiles/Bullet.prefab").GetComponent<EnemyBullet>();
        var request = new EnemyProjectileSpawnRequest(prefab, Vector3.zero, Vector3.up,
            1f, 1f, default, 0f, null, default, 0f, 0f, null, 0f,
            overwritesCharacteristic: true, characteristic: EnemyProjectileCharacteristic.Fragile);
        preview.Spawn(new List<EnemyProjectileSpawnRequest> { request });
        var world = preview.SimulationWorld;
        var manager = world.EntityManager;
        using var bullets = manager.CreateEntityQuery(typeof(EnemyProjectileStaticData));
        Entity bullet = bullets.GetSingletonEntity();
        var data = manager.GetComponentData<EnemyProjectileStaticData>(bullet);
        Check(data.Characteristic == EnemyProjectileCharacteristic.Fragile
            && data.DestructionCharacteristic == EnemyProjectileCharacteristic.Indestructible, "Wrong ECS characteristic");
        Check(manager.GetComponentData<URPMaterialPropertyBaseColor>(bullet).Value.Equals(
            EnemyProjectileCharacteristics.ToRenderColour(EnemyProjectileCharacteristics.AnomalyProtectedColour)),
            "Wrong ECS projectile tint");
        Check(manager.IsComponentEnabled<EnemyProjectileBounceEnabled>(bullet), "Ricochet lost its authored type filter");

        using var registryQuery = manager.CreateEntityQuery(typeof(EnemyProjectileCollisionRegistryTag));
        Entity registry = registryQuery.GetSingletonEntity();
        manager.RemoveComponent<EnemyProjectilePreviewCollisionPolicy>(registry);
        var target = new EnemyProjectileCollisionTarget
        {
            TargetId = 7, Kind = EnemyProjectileCollisionTargetKind.Interceptor,
            IsCircle = 1, Center = float2.zero, PreviousCenter = float2.zero, Radius = .5f, DestroysNormal = 1
        };
        manager.GetBuffer<EnemyProjectileCollisionTarget>(registry).Add(target);
        world.GetOrCreateSystem<ProjectileInterceptorSystem>().Update(world.Unmanaged);
        Check(CurrentResolution() == EnemyProjectileResolutionKind.None, "Interceptor bypassed ECS protection");

        var purge = new EnemyProjectilePurgeField { Radius = 5f, DestructionPolicy = EnemyProjectileDestructionPolicy.NormalAndFragile };
        manager.AddBuffer<EnemyProjectilePurgeField>(registry).Add(purge);
        var purgeSystem = world.GetOrCreateSystem<ProjectilePurgeFieldSystem>();
        purgeSystem.Update(world.Unmanaged);
        Check(CurrentResolution() == EnemyProjectileResolutionKind.None, "Black Hole purge bypassed ECS protection");
        purge.SystemCleanup = 1;
        var fields = manager.GetBuffer<EnemyProjectilePurgeField>(registry);
        fields[0] = purge;
        purgeSystem.Update(world.Unmanaged);
        Check(CurrentResolution() == EnemyProjectileResolutionKind.Expired, "System cleanup was blocked");

        manager.SetComponentData(bullet, new EnemyProjectileResolution());
        target.Kind = EnemyProjectileCollisionTargetKind.PlayerShip;
        var targets = manager.GetBuffer<EnemyProjectileCollisionTarget>(registry);
        targets[0] = target;
        world.GetOrCreateSystem<ProjectilePlayerCollisionSystem>().Update(world.Unmanaged);
        Check(CurrentResolution() == EnemyProjectileResolutionKind.HitPlayer, "Authored hit cleanup changed");

        manager.SetComponentData(bullet, new EnemyProjectileResolution());
        manager.SetComponentData(bullet, new EnemyProjectileRemainingLifetime { Value = .01f });
        world.SetTime(new Unity.Core.TimeData(.02, .02f));
        world.GetOrCreateSystem<ProjectileLifetimeSystem>().Update(world.Unmanaged);
        Check(CurrentResolution() == EnemyProjectileResolutionKind.Expired, "Lifetime cleanup was blocked");

        EnemyProjectileResolutionKind CurrentResolution() => manager.GetComponentData<EnemyProjectileResolution>(bullet).Kind;
    }

    public static void ProjectileProtectionSpecialProjectiles()
    {
        var plan = ProjectileProtectionPlan(false);
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Prefub/Enemy Projectiles/Bullet.prefab").GetComponent<EnemyBullet>();
        foreach (var type in new[] { EnemyProjectileType.Composite, EnemyProjectileType.Laser })
        {
            using var preview = new EnemyProjectilePreviewWorld();
            preview.ConfigureAnomalies(plan, new BattleAnomalySimulation(plan));
            var settings = new EnemyShootingSettings();
            settings.SetProjectileType(type);
            Set(settings, "overwriteProjectileCharacteristic", true);
            Set(settings, "projectileCharacteristic", EnemyProjectileCharacteristic.Fragile);
            var requests = new List<EnemyProjectileSpawnRequest>();
            EnemyAttackProjectileBuilder.AppendEmitter(requests, prefab, settings, Vector3.zero, Vector3.zero,
                Vector3.up, 3f, 1f, 0f, new EnemyProjectilePrefabSet(prefab));
            preview.Spawn(requests);
            var manager = preview.SimulationWorld.EntityManager;
            using var query = manager.CreateEntityQuery(typeof(EnemyProjectileStaticData));
            using var entities = query.ToEntityArray(Allocator.Temp);
            int hittable = 0;
            foreach (var entity in entities)
            {
                if (manager.HasComponent<EnemyCompositeCenter>(entity)) continue;
                var data = manager.GetComponentData<EnemyProjectileStaticData>(entity);
                Check(data.Characteristic == EnemyProjectileCharacteristic.Fragile
                    && data.DestructionCharacteristic == EnemyProjectileCharacteristic.Indestructible,
                    "Protection did not reach " + type);
                hittable++;
            }
            Check(hittable > 0, "No damaging bodies for " + type);
        }
    }

    public static void ProjectileProtectionRewind()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Waves/2/2_3_extrime.prefab");
        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            var fixture = Object.Instantiate(prefab);
            SceneManager.MoveGameObjectToScene(fixture, scene);
            using var preview = new WaveConductorShootingPreview(fixture.GetComponent<Wave>(),
                new Vector3(0f, -2f), spawnSeed: 17, anomalyPlan: ProjectileProtectionPlan(true));
            preview.EnableSnapshots();
            preview.PrepareInitialState();
            Advance(2f);
            using var snapshot = preview.CaptureSnapshot();
            Advance(5f);
            string expected = preview.ProjectileWorld.ProjectileFingerprint(true);
            Check(!string.IsNullOrEmpty(expected), "Preview wave emitted no projectiles");
            snapshot.Restore();
            Advance(5f);
            Check(expected == preview.ProjectileWorld.ProjectileFingerprint(true), "Protection or Ricochet diverged after rewind");

            void Advance(float seconds) =>
                preview.AdvanceTo(seconds, double.PositiveInfinity, false, maxSteps: 10000, deferPresentation: true);
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }
}

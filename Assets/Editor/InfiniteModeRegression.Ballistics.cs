using Unity.Entities;
using Unity.Transforms;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using System.Collections;

public static partial class InfiniteModeRegression
{
    public static void BallisticsBuffsLifecycle()
    {
        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            using var f = new Fixture();
            f.Start();
            using var buffs = new RunBuffManager(f.run);
            var first = Ship(0);
            var second = Ship(1);
            Check(buffs.Catalog.TryGet(BallisticAcceleratorRunBuff.Key, out _)
                && buffs.Catalog.TryGet(IncreasedCaliberRunBuff.Key, out _), "Missing buff definitions");
            Check(buffs.TryGrant(BallisticAcceleratorRunBuff.Key, out var reason), reason);
            CheckShot(first, 1.04f, 1f);
            Check(buffs.TryGrant(IncreasedCaliberRunBuff.Key, out reason), reason);
            CheckShot(second, 1.04f, 1.05f);
            Check(buffs.TryGrant(BallisticAcceleratorRunBuff.Key, out reason), reason);
            Check(buffs.TryGrant(IncreasedCaliberRunBuff.Key, out reason), reason);
            CheckShot(first, 1.08f, 1.10f);
            var checkpoint = JsonUtility.FromJson<InfiniteRunState>(JsonUtility.ToJson(f.run.Current));
            f.run.Finish(false);
            CheckShot(second, 1f, 1f);
            Check(f.run.TryRestore(checkpoint, out reason), reason);
            CheckShot(second, 1.08f, 1.10f);
            CheckShot(null, 1f, 1f);

            var map = f.Asset<InfiniteMapConfig>();
            Check(System.Array.Exists(map.rewardTiers[0].runBuffIds, id => id == BallisticAcceleratorRunBuff.Key)
                && System.Array.Exists(map.rewardTiers[0].runBuffIds, id => id == IncreasedCaliberRunBuff.Key)
                && map.rewardTiers[0].rarity == ContentRarity.Common, "Both effects belong to Common rewards");

            ParentShip Ship(int slot)
            {
                var go = f.Go("Ballistics ship " + slot);
                SceneManager.MoveGameObjectToScene(go, scene);
                var ship = go.AddComponent<ParentShip>();
                typeof(ParentShip).GetProperty("RunSlot").SetValue(ship, slot);
                Set(ship, "runBuffs", buffs);
                return ship;
            }

            void CheckShot(ParentShip owner, float reach, float size)
            {
                var go = f.Go("Freshly mounted weapon's projectile");
                SceneManager.MoveGameObjectToScene(go, scene);
                go.transform.localScale = Vector3.one * 2f;
                var collider = go.AddComponent<CircleCollider2D>();
                var shot = go.AddComponent<Projectile>();
                shot.Awake();
                var config = new ProjectileRuntimeConfig { projectileLifetime = 2f };
                shot.Init(new ProjectileParams { speed = 7f, maxLength = 10f, direction = Vector3.up },
                    config, owner);
                Near(shot.GetSpeed(), 7f * reach, "Managed velocity");
                Near(shot.maxLength, 10f * reach, "Managed range");
                Near(Field<float>(shot, "remainingLifetime"), 2f, "Managed lifetime");
                Near(collider.radius * go.transform.localScale.x, collider.radius * 2f * size, "Managed collision size");
                shot.ResetState();
                Near(go.transform.localScale.x, 2f, "Pooled projectile scale reset");
                Near(config.projectileLifetime, 2f, "Spawn changed the source recipe");
            }
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    public static void BallisticsBuffsEntityWeapons()
    {
        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            using var f = new Fixture();
            f.Start();
            using var buffs = new RunBuffManager(f.run);
            Check(buffs.TryGrant(BallisticAcceleratorRunBuff.Key, out var reason), reason);
            Check(buffs.TryGrant(IncreasedCaliberRunBuff.Key, out reason), reason);
            var shipObject = f.Go("ECS ballistics owner");
            SceneManager.MoveGameObjectToScene(shipObject, scene);
            var owner = shipObject.AddComponent<ParentShip>();
            typeof(ParentShip).GetProperty("RunSlot").SetValue(owner, 1);
            Set(owner, "runBuffs", buffs);

            using var world = new World("Ballistics regression");
            var manager = world.EntityManager;
            using var spawner = new PlayerProjectileEcsSpawner();
            Set(spawner, "entityWorld", world);
            Set(spawner, "entityManager", manager);
            using var shots = manager.CreateEntityQuery(typeof(PlayerProjectileRemainingRange));
            foreach (string name in new[] { "MiniGunProjectile", "PlasmaGunProjectile", "FlameThrowerProjectile",
                "FreezeThrowerProjectile", "AcidSprayerProjectile", "GammaRayProjectile", "RocketProjectileData",
                "ImpactRelayPrimaryProjectile", "ImpactRelaySecondaryProjectile", "BallLightningProjectileData",
                "CircularProjectileData", "ArcNodesProjectile", "ResonanceSphereProjectile" })
            {
                var data = ProjectileAsset(name);
                var unmodified = JsonUtility.ToJson(data);
                var parameters = new ProjectileParams { speed = 8f, maxLength = 12f, damage = 10f, direction = Vector3.up };
                var normal = Spawn(null);
                var velocity = manager.GetComponentData<PlayerProjectileVelocity>(normal);
                float range = manager.GetComponentData<PlayerProjectileRemainingRange>(normal).Value;
                float life = manager.GetComponentData<PlayerProjectileRemainingLifetime>(normal).Value;
                var scale = manager.GetComponentData<PlayerProjectileScaleState>(normal);
                float visualWidth = manager.GetComponentData<PostTransformMatrix>(normal).Value.c0.x;
                var area = manager.HasComponent<PlayerProjectileBallLightningStaticData>(normal)
                    ? manager.GetComponentData<PlayerProjectileBallLightningStaticData>(normal).AreaRadius : 0f;
                var arc = manager.HasComponent<PlayerProjectileArcNodesStaticData>(normal)
                    ? manager.GetComponentData<PlayerProjectileArcNodesStaticData>(normal) : default;
                var wave = manager.HasComponent<PlayerProjectileResonanceSphereStaticData>(normal)
                    ? manager.GetComponentData<PlayerProjectileResonanceSphereStaticData>(normal) : default;
                manager.DestroyEntity(normal);

                var boosted = Spawn(owner);
                var boostedScale = manager.GetComponentData<PlayerProjectileScaleState>(boosted);
                Near(manager.GetComponentData<PlayerProjectileVelocity>(boosted).Value.y, velocity.Value.y * 1.04f, name + " speed");
                Near(manager.GetComponentData<PlayerProjectileRemainingRange>(boosted).Value, range * 1.04f, name + " range");
                Near(manager.GetComponentData<PlayerProjectileRemainingLifetime>(boosted).Value, life, name + " lifetime");
                Near(boostedScale.RootScale.x, scale.RootScale.x * 1.05f, name + " collision scale");
                Near(boostedScale.InitialRootScale.x, scale.InitialRootScale.x, name + " collision denominator");
                Near(boostedScale.GrowthPerSecond.x, scale.GrowthPerSecond.x * 1.05f, name + " growth");
                Near(manager.GetComponentData<PostTransformMatrix>(boosted).Value.c0.x, visualWidth * 1.05f, name + " visual size");
                if (area > 0f)
                    Near(manager.GetComponentData<PlayerProjectileBallLightningStaticData>(boosted).AreaRadius, area * 1.05f, name + " periodic area");
                if (arc.ConnectionRange > 0f)
                {
                    var actual = manager.GetComponentData<PlayerProjectileArcNodesStaticData>(boosted);
                    Near(actual.ConnectionRange, arc.ConnectionRange * 1.04f, name + " connection range");
                    Near(actual.HitRadius, arc.HitRadius * 1.05f, name + " arc hit radius");
                }
                if (wave.ExplosionRadius > 0f)
                {
                    var boostedWave = manager.GetComponentData<PlayerProjectileResonanceSphereStaticData>(boosted);
                    Near(boostedWave.ExplosionRadius, wave.ExplosionRadius * 1.05f, name + " detonation radius");
                    Near(boostedWave.DetonationY, wave.DetonationY * 1.04f, name + " detonation reach from origin");
                }
                Check(JsonUtility.ToJson(data) == unmodified, name + " source asset changed");
                manager.DestroyEntity(boosted);

                Entity Spawn(ParentShip ownerForShot)
                {
                    bool success = name == "BallLightningProjectileData"
                        ? spawner.TrySpawnBallLightning(data, default, parameters, ownerForShot, 1f, 2f, .5f, ~0)
                        : spawner.TrySpawn(data, default, parameters, ownerForShot);
                    Check(success, name + " ECS spawn");
                    return shots.GetSingletonEntity();
                }
            }

            var rocket = ProjectileAsset("RocketProjectileData").CreateRuntimeConfig();
            Check(spawner.TrySpawnExplosion(rocket.explosionPrefab, 10f, rocket.explosionDamageType,
                false, 2f, Vector3.zero, owner), "Explosion spawn");
            using var explosions = manager.CreateEntityQuery(typeof(PlayerProjectileExplosionData));
            Near(explosions.GetSingleton<PlayerProjectileExplosionData>().Radius, 2.1f, "Explosion collision radius");

            var drill = ProjectileAsset("DrillContactPulse");
            var contact = new ProjectileParams { direction = Vector3.up, damage = 10f };
            using var contacts = manager.CreateEntityQuery(typeof(PlayerContactAttackData));
            Check(spawner.TrySpawnContact(drill, default, contact, null), "Baseline contact spawn");
            var entity = contacts.GetSingletonEntity();
            var baseline = manager.GetBuffer<PlayerContactPolygonVertex>(entity).ToNativeArray(Unity.Collections.Allocator.Temp);
            using (baseline)
            {
                manager.DestroyEntity(entity);
                Check(spawner.TrySpawnContact(drill, default, contact, owner), "Buffed contact spawn");
                var vertices = manager.GetBuffer<PlayerContactPolygonVertex>(contacts.GetSingletonEntity());
                for (int i = 0; i < vertices.Length; i++)
                {
                    Near(vertices[i].LocalPosition.x, baseline[i].LocalPosition.x * 1.05f, "Drill contact width");
                    Near(vertices[i].LocalPosition.y, baseline[i].LocalPosition.y * 1.04f, "Drill contact reach");
                }
            }
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    public static void BallisticsBuffsContinuousBeams()
    {
        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            using var f = new Fixture();
            f.Start();
            using var buffs = new RunBuffManager(f.run);
            var go = f.Go("Beam owner");
            SceneManager.MoveGameObjectToScene(go, scene);
            var owner = go.AddComponent<ParentShip>();
            typeof(ParentShip).GetProperty("RunSlot").SetValue(owner, 0);
            Set(owner, "runBuffs", buffs);
            var beamObject = f.Go("Continuous beam");
            SceneManager.MoveGameObjectToScene(beamObject, scene);
            var beam = beamObject.AddComponent<LaserWeapon>();
            beam.SetOwner(owner);
            Set(beam, "currentStats", new WeaponRuntimeStats(1f, 0f, 0f, 1f, 8f, 0f, 1, 1, 0f, 0f, 0, 0f));
            var type = typeof(ContinuousBeamWeapon);
            type.GetMethod("EnsureBeamRenderer", Fields).Invoke(beam, null);
            var renderer = beam.GetComponentInChildren<LineRenderer>(true);
            CheckBeam(8f, .16f);
            Check(buffs.TryGrant(BallisticAcceleratorRunBuff.Key, out var reason), reason);
            CheckBeam(8.32f, .16f);
            Check(buffs.TryGrant(IncreasedCaliberRunBuff.Key, out reason), reason);
            CheckBeam(8.32f, .168f);
            f.run.Finish(false);
            CheckBeam(8f, .16f);

            void CheckBeam(float length, float width)
            {
                type.GetMethod("RefreshBeam", Fields).Invoke(beam, new object[] { (LayerMask)0 });
                Near(Vector3.Distance(renderer.GetPosition(0), renderer.GetPosition(1)), length, "Beam length");
                Near(renderer.startWidth, width, "Beam width");
                Near(renderer.endWidth, width, "Beam end width");
            }
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    public static IEnumerator BallisticsBuffsBeamCollision()
    {
        using var f = new Fixture();
        f.Start();
        using var buffs = new RunBuffManager(f.run);
        var owner = f.Go("Beam collision owner").AddComponent<ParentShip>();
        typeof(ParentShip).GetProperty("RunSlot").SetValue(owner, 0);
        Set(owner, "runBuffs", buffs);
        var beam = f.Go("Beam collision weapon").AddComponent<LaserWeapon>();
        beam.transform.position = new Vector3(50f, 50f);
        beam.SetOwner(owner);
        Set(beam, "currentStats", new WeaponRuntimeStats(1f, 0f, 0f, 1f, 8f, 0f, 1, 1, 0f, 0f, 0, 0f));
        var type = typeof(ContinuousBeamWeapon);
        type.GetMethod("EnsureBeamRenderer", Fields).Invoke(beam, null);

        var targetObject = f.Go("Only the enlarged beam can touch this target");
        targetObject.transform.position = new Vector3(50.122f, 53f);
        targetObject.AddComponent<CircleCollider2D>().radius = .04f;
        var enemy = targetObject.AddComponent<Enemy>();
        Set(enemy, "DoHaveBuff", false);
        targetObject.SetActive(true);
        Physics2D.SyncTransforms();

        Check(TraceHit() == null, "Baseline beam hit an enemy outside its width");
        Check(buffs.TryGrant(IncreasedCaliberRunBuff.Key, out var reason), reason);
        Check(TraceHit() == enemy, "Expanded beam did not hit the enemy at its edge");
        yield return null;

        Enemy TraceHit()
        {
            type.GetMethod("RefreshBeam", Fields).Invoke(beam, new object[] { (LayerMask)~0 });
            return (Enemy)type.GetField("beamTarget", Fields).GetValue(beam);
        }
    }

    private static ProjectileData ProjectileAsset(string name)
    {
        var result = AssetDatabase.LoadAssetAtPath<ProjectileData>($"Assets/Prefub/Data/ProjectileData/{name}.asset");
        Check(result != null, "Missing projectile data: " + name);
        return result;
    }
}

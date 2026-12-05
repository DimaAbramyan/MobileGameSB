using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEditor;
using UnityEngine;

public static partial class InfiniteModeRegression
{
    public static void CombatConversionReversalBatch()
    {
        var mode = AssetDatabase.LoadAssetAtPath<InfiniteModeConfig>(BattleAnomalyEditorTools.ModePath);
        Check(mode.runBuffCatalog.TryGet(ReversalRunBuff.Key, out var definition) && definition.CanOffer(null),
            "Reversal lacks a valid ECS projectile");
        var projectile = AssetDatabase.LoadAssetAtPath<ProjectileData>("Assets/Config/Infinite/ReversalProjectile.asset");
        using var world = new World("Reversal conversion regression");
        var manager = world.EntityManager;
        using var spawner = new PlayerProjectileEcsSpawner();
        Set(spawner, "entityWorld", world);
        Set(spawner, "entityManager", manager);
        Check(spawner.Prewarm(projectile), "Reversal entity prefab did not compile");
        using var query = manager.CreateEntityQuery(typeof(PlayerProjectileHoming), typeof(PlayerProjectileStaticData));
        var spawn = typeof(PlayerProjectileEcsSpawner).GetMethod("SpawnReversal", Fields);
        var positions = Enumerable.Range(0, 2000).Select(i => new Vector3(i * .01f, 1f, 0f)).ToList();
        var watch = Stopwatch.StartNew();
        spawn.Invoke(spawner, new object[] { projectile, positions, null, 2f, 9f, 12f, 540f });
        watch.Stop();
        Check(query.CalculateEntityCount() == positions.Count, "A converted shot was lost or duplicated");
        using var entities = query.ToEntityArray(Allocator.Temp);
        var seen = new HashSet<float>();
        foreach (var entity in entities)
        {
            var pose = manager.GetComponentData<LocalTransform>(entity);
            seen.Add(pose.Position.x);
            Near(pose.Position.y, 1f, "Incorrect spawn point");
            Near(manager.GetComponentData<PlayerProjectileVelocity>(entity).Value.y, 9f, "Reversal speed");
            Near(manager.GetComponentData<PlayerProjectileDamage>(entity).Value, 2f, "Reversal damage");
            Near(manager.GetComponentData<PlayerProjectileRemainingRange>(entity).Value, 12f, "Reversal range");
            Near(manager.GetComponentData<PlayerProjectileHoming>(entity).RotationSpeedDegrees, 540f, "Reversal homing");
            Check(manager.GetComponentData<PlayerProjectileStaticData>(entity).IsReversal == 1, "Missing conversion identity");
        }
        Check(seen.Count == positions.Count, "Converted shots did not use unique positions");
        spawner.ClearForLevelTransition();
        Check(query.IsEmpty, "Converted projectiles survived transition");
        UnityEngine.Debug.Log($"Reversal batch: {positions.Count:N0} ECS shots in {watch.Elapsed.TotalMilliseconds:0.##} ms.");
    }

    public static void CombatConversionReversalPurge()
    {
        using var preview = new EnemyProjectilePreviewWorld();
        var world = preview.SimulationWorld;
        var manager = world.EntityManager;
        var cleanupBuffer = world.GetOrCreateSystemManaged<EndFixedStepSimulationEntityCommandBufferSystem>();
        using var registryQuery = manager.CreateEntityQuery(typeof(EnemyProjectileCollisionRegistryTag));
        Entity registry = registryQuery.GetSingletonEntity();
        manager.SetComponentData(registry, new EnemyProjectileCollisionRegistryTag { CaptureReversalPositions = 1 });
        var purgeFields = manager.AddBuffer<EnemyProjectilePurgeField>(registry);
        purgeFields.Add(new EnemyProjectilePurgeField { Center = new float2(1f, 2f), Radius = .5f,
            DestructionPolicy = EnemyProjectileDestructionPolicy.NormalAndFragile });
        Entity normal = Create(new float3(1f, 2f, 0f), protectedByAnomaly: false, expired: false);
        Entity protectedShot = Create(new float3(1f, 2f, 0f), protectedByAnomaly: true, expired: false);
        _ = Create(new float3(3f, 2f, 0f), protectedByAnomaly: false, expired: true);
        world.GetOrCreateSystem<ProjectilePurgeFieldSystem>().Update(world.Unmanaged);
        var cleanup = world.GetOrCreateSystem<ProjectileCleanupSystem>();
        cleanup.Update(world.Unmanaged);
        var events = manager.GetBuffer<EnemyProjectileResolutionEvent>(registry);
        Check(events.Length == 1 && events[0].Kind == EnemyProjectileResolutionKind.Purged
            && events[0].Position.Equals(new float3(1f, 2f, 0f)), "Purge did not emit exactly one conversion");
        cleanupBuffer.Update();
        Check(manager.Exists(protectedShot) && !manager.Exists(normal), "Protection or normal cleanup changed");
        events = manager.GetBuffer<EnemyProjectileResolutionEvent>(registry);
        events.Clear();
        purgeFields = manager.GetBuffer<EnemyProjectilePurgeField>(registry);
        var systemClear = purgeFields[0];
        systemClear.SystemCleanup = 1;
        purgeFields[0] = systemClear;
        world.GetOrCreateSystem<ProjectilePurgeFieldSystem>().Update(world.Unmanaged);
        cleanup.Update(world.Unmanaged);
        Check(manager.GetBuffer<EnemyProjectileResolutionEvent>(registry).Length == 0, "System clear emitted a conversion");
        cleanupBuffer.Update();

        Entity Create(float3 position, bool protectedByAnomaly, bool expired)
        {
            var entity = manager.CreateEntity(typeof(EnemyProjectileResolution), typeof(EnemyProjectileDamage),
                typeof(EnemyProjectileStaticData), typeof(LocalTransform));
            manager.SetComponentData(entity, LocalTransform.FromPosition(position));
            manager.SetComponentData(entity, new EnemyProjectileStaticData
                { Characteristic = EnemyProjectileCharacteristic.Fragile, ProtectedByAnomaly = protectedByAnomaly ? (byte)1 : (byte)0 });
            if (expired) manager.SetComponentData(entity, new EnemyProjectileResolution { Kind = EnemyProjectileResolutionKind.Expired });
            return entity;
        }
    }

    public static void TransmutationDestructionEvents()
    {
        using var preview = new EnemyProjectilePreviewWorld();
        World world = preview.SimulationWorld;
        EntityManager manager = world.EntityManager;
        var commandBuffer = world.GetOrCreateSystemManaged<EndFixedStepSimulationEntityCommandBufferSystem>();
        using var query = manager.CreateEntityQuery(typeof(EnemyProjectileCollisionRegistryTag));
        Entity registry = query.GetSingletonEntity();
        manager.SetComponentData(registry, new EnemyProjectileCollisionRegistryTag
            { CaptureMetalDropPositions = 1, CaptureReversalPositions = 1 });
        Create(1, new EnemyProjectileResolution { Kind = EnemyProjectileResolutionKind.Intercepted, TargetId = 7 });
        Create(2, new EnemyProjectileResolution { Kind = EnemyProjectileResolutionKind.Expired, DestroyedByPlayer = 1 });
        Create(3, new EnemyProjectileResolution { Kind = EnemyProjectileResolutionKind.Expired, LifetimeExpired = 1 });
        Create(4, new EnemyProjectileResolution { Kind = EnemyProjectileResolutionKind.Expired });
        Create(6, new EnemyProjectileResolution { Kind = EnemyProjectileResolutionKind.HitPlayer, TargetId = 8 });
        var cleanup = world.GetOrCreateSystem<ProjectileCleanupSystem>();
        cleanup.Update(world.Unmanaged);
        var events = manager.GetBuffer<EnemyProjectileResolutionEvent>(registry);
        var dropPositions = new HashSet<float>();
        var reversalPositions = new HashSet<float>();
        foreach (var item in events)
        {
            if (item.DropsMetal != 0) Check(dropPositions.Add(item.Position.x), "Duplicate metal drop");
            if (item.HasPosition != 0 && item.Kind is EnemyProjectileResolutionKind.Intercepted or EnemyProjectileResolutionKind.Purged)
                reversalPositions.Add(item.Position.x);
        }
        Check(dropPositions.SetEquals(new[] { 1f, 2f }), "Metal dropped from a non-player destruction or used a wrong position");
        Check(reversalPositions.SetEquals(new[] { 1f, 2f }), "Metal attribution altered Reversal");
        events.Clear();
        commandBuffer.Update();
        cleanup.Update(world.Unmanaged);
        Check(manager.GetBuffer<EnemyProjectileResolutionEvent>(registry).Length == 0, "An already destroyed projectile was resolved twice");

        manager.SetComponentData(registry, new EnemyProjectileCollisionRegistryTag { CaptureMetalDropPositions = 1 });
        Create(7, new EnemyProjectileResolution { Kind = EnemyProjectileResolutionKind.Expired, DestroyedByPlayer = 1 });
        cleanup.Update(world.Unmanaged);
        events = manager.GetBuffer<EnemyProjectileResolutionEvent>(registry);
        Check(events.Length == 1 && events[0].DropsMetal != 0 && events[0].HasPosition == 0 && events[0].Position.x == 7f,
            "Metal depends on Reversal position capture");
        commandBuffer.Update();

        void Create(float x, EnemyProjectileResolution resolution)
        {
            var entity = manager.CreateEntity(typeof(EnemyProjectileResolution), typeof(EnemyProjectileDamage), typeof(LocalTransform));
            manager.SetComponentData(entity, LocalTransform.FromPosition(new float3(x, 2f, 0f)));
            manager.SetComponentData(entity, resolution);
        }
    }

    public static void TransmutationUsesOrdinaryMetalPickups()
    {
        using var preview = new GrazingPreview();
        using var b = new BuffFixture(createGameObject: preview.Create);
        b.Grant(TransmutationRunBuff.Key);
        b.Grant("metal-bonus");
        b.Grant(SelfAssemblyRunBuff.Key);
        var host = b.f.Go("Transmutation loot fixture");
        var container = new Zenject.DiContainer { DefaultParent = host.transform };
        container.BindInstance(b.f.wallet);
        container.BindInstance(b.buffs);
        using var pickups = new MetalPickupController(container);
        var registry = host.AddComponent<EnemyProjectileCollisionRegistry>();
        Set(registry, "runBuffs", b.buffs);
        Set(registry, "metalPickups", pickups);
        var level = AssetDatabase.LoadAssetAtPath<LevelConfig>("Assets/Config/Levels/Level_1.asset");
        Set(registry, "projectileMetalPrefab", level.MetalPickupPrefab);
        var drop = typeof(EnemyProjectileCollisionRegistry).GetMethod("DropProjectileMetal", Fields);
        Vector3 position = new(1.5f, -2f, 0f);
        drop.Invoke(registry, new object[] { position });
        b.Grant(TransmutationRunBuff.Key);
        drop.Invoke(registry, new object[] { position });
        var spawned = host.GetComponentsInChildren<MetalPickup>(true);
        try
        {
            Check(spawned.Length == 2 && spawned[0].MetalAmount == 1 && spawned[1].MetalAmount == 2
                && spawned.All(pickup => pickup.transform.position == position), "Rank or position of ordinary metal pickups");
            int before = b.f.wallet.Metal;
            Check((bool)typeof(MetalPickup).GetMethod("TryApplyCollection", Fields).Invoke(spawned[1], new object[] { b.ships[0] }),
                "Metal could not be collected through the ordinary resource path");
            Check(b.f.wallet.Metal == before + 2 && b.f.run.Current.runBuffs.TryGetMetalRemainder(out decimal remainder) && remainder > 0m,
                "Pickup did not participate in the metal bonus");
            Check((int)typeof(ParentShip).GetProperty("SelfAssemblyMetal", Fields).GetValue(b.ships[0]) == 2,
                "Collecting dropped metal did not credit Self Assembly");
        }
        finally
        {
            foreach (var pickup in spawned) UnityEngine.Object.DestroyImmediate(pickup.gameObject);
        }
    }

    public static void CombatConversionLensSelectionAndGeometry()
    {
        using var preview = new GrazingPreview();
        using var b = new BuffFixture(createGameObject: preview.Create);
        var mode = b.f.config;
        Check(mode.runBuffCatalog.TryGet(LensDistortionRunBuff.Key, out var lens), "Lens is missing in the catalog");
        Check(!b.buffs.CanOffer(lens), "Lens offered to a team without a laser");
        var beam = b.f.Go("Test laser").AddComponent<LaserWeapon>();
        b.ships[1].GetComponent<WeaponController>().weapons.Add(beam);
        Check(b.buffs.CanOffer(lens), "Laser on the reserve ship did not make Lens eligible");
        var map = b.f.Asset<InfiniteMapConfig>();
        map.infiniteMode = mode;
        map.blueprintWeight = map.firstAnomalyChance = map.lastAnomalyChance = 0f;
        map.resourceWeight = .001f;
        foreach (var tier in map.rewardTiers)
        {
            tier.runBuffWeight = tier.rarity == ContentRarity.Epic ? 1f : 0f;
            if (tier.rarity == ContentRarity.Epic) tier.runBuffIds = new[] { LensDistortionRunBuff.Key };
        }
        Check(InfiniteMapGenerator.Generate(map, 53).nodes.All(node => node.reward?.runBuffId != lens.Id), "Map offered Lens without a laser");
        Check(InfiniteMapGenerator.Generate(map, 53, null, null, null, true).nodes.Any(node => node.reward?.runBuffId == lens.Id),
            "Map did not offer Lens with a laser");
        b.Grant(lens.Id);
        Check(!b.buffs.CanOffer(lens), "Lens level cap did not remove it");
        var state = JsonUtility.FromJson<InfiniteRunState>(JsonUtility.ToJson(b.f.run.Current));
        Check(b.f.run.TryRestore(state, out _), "Lens level did not restore");
        b.buffs.BindTeam(b.player);
        b.Grant(BallisticAcceleratorRunBuff.Key);
        b.Grant(IncreasedCaliberRunBuff.Key);
        var settings = (RunBuffModifiers)typeof(ParentShip).GetProperty("WeaponRunModifiers", Fields).GetValue(b.ships[1]);
        Near(settings.LensDamageMultiplier, .75f, "Lens damage factor");
        Check(settings.WeaponRange > 1f && settings.DamageRadius > 1f, "Lens lost other beam modifiers");

        var bounds = new Rect(-2f, -2f, 4f, 4f);
        var screen = new EnemyProjectileScreenSettings(true, bounce: true, edges: EnemyChildAttackBoundaries.All,
            overrideBounceTime: true, maximumBounces: settings.LensReflections);
        var segments = new List<EnemyLaserState>();
        foreach (float side in new[] { -1f, 1f })
        {
            Vector2 heading = Quaternion.Euler(0f, 0f, side * settings.LensSideAngle) * Vector2.up;
            EnemyLaserGeometryUtility.BuildPath(Vector2.zero, heading, 12f, .16f * settings.DamageRadius, bounds, screen, segments);
            Check(segments.Count == 3 && segments[0].Direction.y > 0f && segments[1].Direction.y < 0f, "Side ray did not reflect twice");
            Near(segments.Sum(s => s.Length), 12f, "Reflections changed range");
            Near(segments[0].Width, .16f * settings.DamageRadius, "Side width changed");
        }
        EnemyLaserGeometryUtility.BuildPath(Vector2.zero, Vector2.up, 12f, .16f, bounds, default, segments);
        Check(segments.Count == 1, "Main ray reflected");
    }
}

using System;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

public static partial class InfiniteModeRegression
{
    public static void BarrierBuffsCombatAndCheckpoint()
    {
        using var preview = new GrazingPreview();
        using var b = new BuffFixture(createGameObject: preview.Create);
        var first = b.ships[0];
        var second = b.ships[1];
        b.Grant(CrystallizationRunBuff.Key, 2);
        b.Grant(EnergyOverloadRunBuff.Key);
        var barrier = first.GetComponent<ExtraHealthPassive>();
        int notifications = 0;
        barrier.OnBarrierHealthChanged += _ => notifications++;
        Near(first.AddBarrier(ShipBarrierType.Temporary, 3f), 3f, "Crystallization changed the total grant");
        Near(first.GetBarrier(ShipBarrierType.Permanent), 2f, "Wrong number of converted units");
        Near(first.GetBarrier(ShipBarrierType.Temporary), 1f, "Wrong remaining temporary grant");
        Check(notifications == 1, "Crystallization published multiple barrier changes");
        second.AddBarrier(ShipBarrierType.Temporary, .5f);
        var damage = new DealDamageManager();
        var target = new AnomalyDamageProbe();
        damage.DealDamage(target, first, 100f);
        Near(target.Damage, 115f, "Energy Overload I damage");
        damage.DealDamage(target, second, 100f);
        Near(target.Damage, 102.5f, "Partner or fractional barrier damage");
        b.Grant(EnergyOverloadRunBuff.Key);
        second.AddBarrier(ShipBarrierType.Permanent, 7f);
        damage.DealDamage(target, second, 100f);
        Near(target.Damage, 150f, "Energy Overload II cap");

        b.Grant(AbsoluteContourRunBuff.Key);
        b.Grant(RetaliationRunBuff.Key);
        Check(first.TryTakeConfiguredDamage(6f), "Hit through the shield and both barriers failed");
        Near(first.CurrentShieldPoints, 2f, "Contour did not refill the shield after impact");
        Near(first.CurrentHealthPoints, 9f, "Shield restoration canceled hull damage from the same hit");
        Near(first.GetBarrier(ShipBarrierType.Permanent) + first.GetBarrier(ShipBarrierType.Temporary), 0f, "Consumed barriers reappeared");
        Check(b.player.Effects.HasEffect(PlayerEffectType.Retaliation, PlayerEffectScope.SingleShip, first)
            && !b.player.Effects.HasEffect(PlayerEffectType.Retaliation, PlayerEffectScope.SingleShip, second), "Contour interfered with Retaliation");
        damage.DealDamage(target, first, 100f);
        Near(target.Damage, 100f, "Destroyed barriers still boosted damage");

        b.Grant(EmergencyShieldRunBuff.Key, 2);
        Check(second.TryTakeConfiguredDamage(2f), "Partner shield could not break");
        Near(second.CurrentShieldPoints, 0f, "Receiving or converting barriers fired Contour");
        Near(second.GetBarrier(ShipBarrierType.Permanent), 9f, "Emergency Shield did not fill the remaining conversion limit");
        Near(second.GetBarrier(ShipBarrierType.Temporary), .5f, "Emergency Shield lost the unconverted fraction");
        b.Grant(DangerCloseRunBuff.Key);
        var record = typeof(RunBuffManager).GetMethod("RecordGrazingCharge", Fields);
        b.f.run.Current.runBuffs.grazingBarrierSecond = 299;
        record.Invoke(b.buffs, new object[] { second });
        Near(second.GetBarrier(ShipBarrierType.Temporary), 1.5f, "Danger Close did not use the normal barrier grant");

        var snapshot = JsonUtility.FromJson<WaveCheckpointData>(JsonUtility.ToJson(b.Snapshot()));
        Check(b.f.checkpoint.IsValid(snapshot) && b.f.run.TryRestore(snapshot.infinite, out _)
            && b.player.RestoreRunState(snapshot.player), "Barrier buff checkpoint restore failed");
        b.buffs.BindTeam(b.player);
        Check(b.f.run.Current.runBuffs.crystallizedFirst == 2f && b.f.run.Current.runBuffs.crystallizedSecond == 2f,
            "Checkpoint lost independent conversion limits");
        first.AddBarrier(ShipBarrierType.Temporary, 1f);
        Near(first.GetBarrier(ShipBarrierType.Temporary), 1f, "Checkpoint reopened the conversion allowance");
        first.SetShieldPoints(0f);
        first.RemoveBarrier(ShipBarrierType.Temporary, 1f);
        Near(first.CurrentShieldPoints, 0f, "Non-damage removal fired Contour");

        var level = b.f.run.Current.level;
        for (int i = 0; i < level.waves.Count; i++) Check(b.f.run.TryCompleteWave(level.levelIndex, i), "Advance wave");
        b.f.run.EnterBetweenLevels();
        second.RemoveBarrier(ShipBarrierType.Temporary, float.MaxValue);
        Check(b.f.run.TryPrepareNextLevel(out string reason), reason);
        second.AddBarrier(ShipBarrierType.Temporary, 2f);
        Near(second.GetBarrier(ShipBarrierType.Permanent), 11f, "Next battle did not reset the allowance or preserve permanent barrier");
    }

    public static void BarrierBuffsSingleShipMutation()
    {
        using var preview = new GrazingPreview();
        using var b = new BuffFixture(createGameObject: preview.Create, shipCount: 1);
        LevelLoader.SelectMutation(b.f.config.environment);
        Check(b.buffs.BindMutationRun(null, 175), "Mutation did not bind");
        b.buffs.BeginMutationBattle(b.player);
        b.Grant(CrystallizationRunBuff.Key, 3);
        b.Grant(EnergyOverloadRunBuff.Key, 2);
        b.Grant(AbsoluteContourRunBuff.Key);
        b.Grant(AnnihilationRunBuff.Key);
        Check(!b.buffs.TryGrant(CrystallizationRunBuff.Key, out _) && !b.buffs.TryGrant(EnergyOverloadRunBuff.Key, out _)
            && !b.buffs.TryGrant(AbsoluteContourRunBuff.Key, out _) && !b.buffs.TryGrant(AnnihilationRunBuff.Key, out _), "Rank cap failed");
        var ship = b.ships[0];
        ship.AddBarrier(ShipBarrierType.Temporary, 4f);
        Near(ship.GetBarrier(ShipBarrierType.Permanent), 3f, "Single-ship Crystallization III");
        var snapshot = JsonUtility.FromJson<RunBuffState>(JsonUtility.ToJson(b.buffs.MutationState));
        Check(b.buffs.BindMutationRun(snapshot, 175), "Single-ship restore failed");
        b.buffs.BeginMutationBattle(b.player, restoring: true);
        ship.AddBarrier(ShipBarrierType.Temporary, 1f);
        Near(ship.GetBarrier(ShipBarrierType.Temporary), 2f, "Restore reset the current battle allowance");
        Check(ship.TryTakeConfiguredDamage(3f), "Single-ship hit failed");
        Near(ship.CurrentShieldPoints, 2f, "Contour requires two ships");
        var target = new AnomalyDamageProbe();
        new DealDamageManager().DealDamage(target, ship, 100f);
        Near(target.Damage, 140f, "Single-ship live barrier damage");
    }

    public static void AnnihilationEcsPolicyAndConversions()
    {
        using var preview = new EnemyProjectilePreviewWorld();
        var world = preview.SimulationWorld;
        var manager = world.EntityManager;
        using var query = manager.CreateEntityQuery(typeof(EnemyProjectileCollisionRegistryTag));
        Entity registry = query.GetSingletonEntity();
        var interceptor = world.GetOrCreateSystem<ProjectileInterceptorSystem>();
        var purge = world.GetOrCreateSystem<ProjectilePurgeFieldSystem>();
        manager.SetComponentData(registry, new EnemyProjectileCollisionRegistryTag
            { UpgradeAbilityDestruction = 1, CaptureMetalDropPositions = 1, CaptureReversalPositions = 1 });
        var targets = manager.GetBuffer<EnemyProjectileCollisionTarget>(registry);
        targets.Add(new EnemyProjectileCollisionTarget { TargetId = 5, Kind = EnemyProjectileCollisionTargetKind.Interceptor,
            IsCircle = 1, Center = float2.zero, PreviousCenter = float2.zero, Radius = 1f,
            DestructionPolicy = EnemyProjectileDestructionPolicy.FragileOnly });
        var normal = Create(0f, EnemyProjectileCharacteristic.Normal);
        var red = Create(0f, EnemyProjectileCharacteristic.Indestructible);
        var immune = Create(0f, EnemyProjectileCharacteristic.Normal, true);
        interceptor.Update(world.Unmanaged);
        Check(Resolution(normal) == EnemyProjectileResolutionKind.Intercepted
            && Resolution(red) == EnemyProjectileResolutionKind.None, "Fragile-only rose by more or less than one category");
        targets = manager.GetBuffer<EnemyProjectileCollisionTarget>(registry);
        var target = targets[0];
        target.DestructionPolicy = EnemyProjectileDestructionPolicy.NormalAndFragile;
        targets[0] = target;
        interceptor.Update(world.Unmanaged);
        Check(Resolution(red) == EnemyProjectileResolutionKind.Intercepted
            && Resolution(immune) == EnemyProjectileResolutionKind.None, "Red or anomaly-protected projectile handled incorrectly");
        Check(manager.GetComponentData<EnemyProjectileStaticData>(red).Characteristic == EnemyProjectileCharacteristic.Indestructible
            && !EnemyProjectileCharacteristics.CanBeDestroyed(EnemyProjectileCharacteristic.Indestructible, true),
            "Annihilation changed authored strength or normal attack policy");

        manager.AddBuffer<EnemyProjectilePurgeField>(registry).Add(new EnemyProjectilePurgeField
            { Center = new float2(3f, 0f), Radius = 1f, DestructionPolicy = EnemyProjectileDestructionPolicy.NormalAndFragile });
        var purged = Create(3f, EnemyProjectileCharacteristic.Indestructible);
        purge.Update(world.Unmanaged);
        Check(Resolution(purged) == EnemyProjectileResolutionKind.Expired, "Ability field did not receive the same promotion");
        var cleanupBuffer = world.GetOrCreateSystemManaged<EndFixedStepSimulationEntityCommandBufferSystem>();
        world.GetOrCreateSystem<ProjectileCleanupSystem>().Update(world.Unmanaged);
        var events = manager.GetBuffer<EnemyProjectileResolutionEvent>(registry);
        Check(events.Length == 3, "Destruction emitted missing or duplicate events");
        foreach (var item in events)
            Check(item.DropsMetal != 0 && item.HasPosition != 0, "Promoted destruction did not feed Transmutation and Reversal");
        cleanupBuffer.Update();

        EnemyProjectileResolutionKind Resolution(Entity entity) => manager.GetComponentData<EnemyProjectileResolution>(entity).Kind;
        Entity Create(float x, EnemyProjectileCharacteristic category, bool protectedByAnomaly = false)
        {
            var entity = manager.CreateEntity(typeof(EnemyProjectileResolution), typeof(EnemyProjectileDamage),
                typeof(EnemyProjectilePreviousPosition), typeof(EnemyProjectileStaticData), typeof(LocalTransform));
            manager.SetComponentData(entity, LocalTransform.FromPosition(new float3(x, 0f, 0f)));
            manager.SetComponentData(entity, new EnemyProjectilePreviousPosition { Value = new float2(x, 0f) });
            manager.SetComponentData(entity, new EnemyProjectileStaticData
                { Characteristic = category, Radius = .15f, ProtectedByAnomaly = protectedByAnomaly ? (byte)1 : (byte)0 });
            return entity;
        }
    }
}

using System;
using System.Collections;
using System.Linq;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

public static partial class InfiniteModeRegression
{
    public static void RareDefensesForTwoShips()
    {
        using var preview = new GrazingPreview();
        using var b = new BuffFixture(createGameObject: preview.Create);
        var first = b.ships[0];
        var second = b.ships[1];
        b.Grant(EmergencyShieldRunBuff.Key, 2);
        b.Grant(RetaliationRunBuff.Key);
        b.Grant(DangerCloseRunBuff.Key);
        foreach (var ship in b.ships)
        {
            Check(ship.TryTakeConfiguredDamage(1f), "Partial shield hit rejected");
            Near(ship.GetBarrier(ShipBarrierType.Temporary), 0f, "Emergency Shield fired before shield break");
            Check(ship.TryTakeConfiguredDamage(1f), "Shield break rejected");
            Near(ship.GetBarrier(ShipBarrierType.Temporary), 2f, "Emergency Shield recipient or rank");
            ship.SetShieldPoints(2f);
            Check(ship.TryTakeConfiguredDamage(2f), "Second shield break rejected");
            Near(ship.GetBarrier(ShipBarrierType.Temporary), 2f, "Shield recovery reset the activation limit");
        }
        Check(first.TryTakeConfiguredDamage(.5f), "Partial barrier hit rejected");
        Near(FireRate(first), 1f, "Fractional barrier damage activated Retaliation early");
        Check(first.TryTakeConfiguredDamage(.5f), "Temporary unit loss rejected");
        Near(FireRate(first), 1.25f, "Retaliation rank I");
        Near(FireRate(second), 1f, "Retaliation leaked to partner");
        var effect = b.player.Effects.ActiveEffects.Single(e => e.Type == PlayerEffectType.Retaliation);
        typeof(PlayerEffect).GetMethod("Tick", Fields).Invoke(effect, new object[] { 3f });
        first.RemoveBarrier(ShipBarrierType.Temporary, float.MaxValue);
        Near(effect.RemainingDuration, 2f, "Removing a barrier outside damage refreshed the effect");
        first.AddBarrier(ShipBarrierType.Permanent, 2f);
        b.Grant(RetaliationRunBuff.Key);
        Check(first.TryTakeConfiguredDamage(1f), "Permanent unit loss rejected");
        Check(b.player.Effects.ActiveEffects.Count(e => e.Type == PlayerEffectType.Retaliation) == 1, "Retaliation stacked");
        Near(effect.RemainingDuration, 5f, "Permanent barrier loss did not refresh duration");
        Near(FireRate(first), 1.4f, "Retaliation rank II");

        var recordGrazing = typeof(RunBuffManager).GetMethod("RecordGrazingCharge", Fields);
        for (int i = 0; i < 299; i++) recordGrazing.Invoke(b.buffs, new object[] { first });
        for (int i = 0; i < 31; i++) recordGrazing.Invoke(b.buffs, new object[] { second });
        Near(first.GetBarrier(ShipBarrierType.Temporary), 0f, "Danger Close triggered early");
        var snapshot = JsonUtility.FromJson<WaveCheckpointData>(JsonUtility.ToJson(b.Snapshot()));
        Check(b.f.checkpoint.IsValid(snapshot) && b.f.run.TryRestore(snapshot.infinite, out _)
            && b.player.RestoreRunState(snapshot.player), "Rare buff checkpoint failed");
        b.buffs.BindTeam(b.player);
        Check(b.f.run.Current.runBuffs.emergencyShieldUsed == 3 && b.f.run.Current.runBuffs.grazingBarrierSecond == 31,
            "Checkpoint lost per-ship progress");
        Near(FireRate(first), 1.4f, "Checkpoint lost retaliation");
        recordGrazing.Invoke(b.buffs, new object[] { first });
        Near(first.GetBarrier(ShipBarrierType.Temporary), 1f, "Checkpoint lost the first ship's 299 charges");
        Check(b.f.run.Current.runBuffs.grazingBarrierFirst == 0 && b.f.run.Current.runBuffs.grazingBarrierSecond == 31,
            "Grazing remainder changed for the other ship");

        var level = b.f.run.Current.level;
        for (int i = 0; i < level.waves.Count; i++)
            Check(b.f.run.TryCompleteWave(level.levelIndex, i), "Could not complete the test wave");
        b.f.run.EnterBetweenLevels();
        Check(b.f.run.TryPrepareNextLevel(out string reason), reason);
        Check(b.f.run.Current.runBuffs.emergencyShieldUsed == 0 && b.f.run.Current.runBuffs.grazingBarrierSecond == 31,
            "Next battle did not reset the right counters");
        Near(FireRate(first), 1f, "Retaliation carried into the next battle");

        static float FireRate(ParentShip ship) =>
            (float)typeof(ParentShip).GetProperty("RunDynamicFireRateMultiplier", Fields).GetValue(ship);
    }

    public static void RareDefensesForOneMutationShip()
    {
        using var preview = new GrazingPreview();
        using var b = new BuffFixture(createGameObject: preview.Create, shipCount: 1);
        LevelLoader.SelectMutation(b.f.config.environment);
        Check(b.buffs.BindMutationRun(null, 123), "Mutation run could not attach its state");
        b.buffs.BeginMutationBattle(b.player);
        foreach (var key in new[] { EmergencyShieldRunBuff.Key, DangerCloseRunBuff.Key, RetaliationRunBuff.Key, TransmutationRunBuff.Key })
        {
            Check(b.buffs.Catalog.TryGet(key, out var definition) && definition.Rarity == ContentRarity.Rare
                && definition.SupportsMode(BattleMode.Mutation) && definition.SupportsMode(BattleMode.Infinite)
                && !definition.SupportsMode(BattleMode.Classic), "Combat buff mode or rarity");
            b.Grant(key, 2);
            Check(!b.buffs.TryGrant(key, out _), "Third rank was granted");
        }
        var ship = b.ships[0];
        Check(ship.TryTakeConfiguredDamage(2f), "Mutation shield hit rejected");
        Near(ship.GetBarrier(ShipBarrierType.Temporary), 2f, "Emergency Shield requires two ships");
        Set(ship, "damageInvulnerableUntil", -1f);
        var record = typeof(RunBuffManager).GetMethod("RecordGrazingCharge", Fields);
        for (int i = 0; i < 229; i++) record.Invoke(b.buffs, new object[] { ship });
        var begin = typeof(PlayerController).GetMethod("BeginGrazing", Fields);
        var award = typeof(PlayerController).GetMethod("TryAwardGrazing", Fields);
        begin.Invoke(b.player, new object[] { true });
        for (int i = 0; i <= 20; i++)
            Check((bool)award.Invoke(b.player, new object[] { ship }), "Mutation grazing rejected");
        Check(b.player.GrazingCount == 20 && b.buffs.MutationState.grazingBarrierFirst == 249,
            "A graze at the charge cap was counted as a newly received charge");
        typeof(PlayerController).GetMethod("ApplyGrazingDamageLoss", Fields).Invoke(b.player, null);
        Check(b.player.GrazingCount < 20 && b.buffs.MutationState.grazingBarrierFirst == 249,
            "Losing current charges changed Danger Close progress");
        b.buffs.EndMutationBattle();
        var save = JsonUtility.FromJson<RunBuffState>(JsonUtility.ToJson(b.buffs.MutationState));
        Check(b.buffs.BindMutationRun(save, 123), "Mutation state failed to load");
        b.buffs.BeginMutationBattle(b.player);
        begin.Invoke(b.player, new object[] { true });
        Check((bool)award.Invoke(b.player, new object[] { ship }), "Mutation grazing after restoring a run rejected");
        Near(ship.GetBarrier(ShipBarrierType.Temporary), 3f, "Danger Close rank II or persistent progress");
        Check(b.buffs.MutationState.grazingBarrierFirst == 0 && b.buffs.MutationState.emergencyShieldUsed == 0,
            "Mutation boundary did not reset the right counters");
        b.buffs.EndMutationRun();
        Check(!b.buffs.IsActive && b.buffs.GetLevel(TransmutationRunBuff.Key) == 0, "Mutation state leaked out of the run");
    }

    public static void ShipBarrierDamageAndAbility()
    {
        using var b = new BuffFixture();
        var ship = b.ships[0];
        var second = b.ships[1];
        Check(ship.GetBarrier(ShipBarrierType.Temporary) == 0f && ship.GetBarrier(ShipBarrierType.Permanent) == 0f,
            "New ship already had barriers");
        Near(ship.AddBarrier(ShipBarrierType.Temporary, 2f), 2f, "First temporary grant");
        Near(ship.AddBarrier(ShipBarrierType.Temporary, 1f), 1f, "Temporary barrier did not stack");
        Near(ship.AddBarrier(ShipBarrierType.Permanent, 1f), 1f, "First permanent grant");
        Near(ship.AddBarrier(ShipBarrierType.Permanent, 3f), 3f, "Permanent barrier did not stack");

        Check(ship.TryTakeConfiguredDamage(1.25f), "Shield hit rejected");
        Verify(.75f, 3f, 4f, 10f);
        Check(ship.TryTakeConfiguredDamage(1.25f), "Shield and temporary hit rejected");
        Verify(0f, 2.5f, 4f, 10f);
        Check(ship.TryTakePeriodicDamage(3.5f), "Temporary and permanent hit rejected");
        Verify(0f, 0f, 3f, 10f);
        Check(ship.TryTakeConfiguredDamage(4f), "Permanent and hull hit rejected");
        Verify(0f, 0f, 0f, 9f);
        Check(ship.IsDamageInvulnerable && !ship.TryTakeDamage(1f), "Hull invulnerability was lost");

        Set(ship, "damageInvulnerableUntil", -1f);
        ship.SetShieldPoints(2f);
        Check(ship.TryTakeConfiguredDamage(1f, EnemyDamageType.Chemical), "Chemical hit rejected");
        Verify(1f, 0f, 0f, 9f);
        ship.SetShieldPoints(.65f);
        ship.AddBarrier(ShipBarrierType.Temporary, .5f);
        Check(ship.TryTakeConfiguredDamage(2f, EnemyDamageType.Kinetick), "Kinetic hit rejected");
        Verify(0f, 0f, 0f, 9f - .5f * 1.35f);

        second.SetHealthPoints(5f);
        var shieldAbility = ship.gameObject.AddComponent<ShieldCreateAbility>();
        Set(shieldAbility, "extraHealthAmount", 2.5f);
        Check(shieldAbility.Activate(ship) && shieldAbility.Activate(ship), "Shield ability rejected its target");
        Near(second.GetBarrier(ShipBarrierType.Temporary), 5f, "Shield did not issue stacking temporary barrier");
        Near(second.GetBarrier(ShipBarrierType.Permanent), 0f, "Shield issued permanent barrier");
        Near(second.CurrentShieldPoints, 2f, "Shield ability changed the target's shield");
        b.select.SwitchShip();
        Check(b.player.CurrentShip == second, "Test ship did not switch");
        Near(ship.GetBarrier(ShipBarrierType.Temporary), 0f, "Barriers moved between ships");
        Near(second.RemoveBarrier(ShipBarrierType.Temporary, 2f), 2f, "Could not remove temporary barrier");
        Near(second.GetBarrier(ShipBarrierType.Temporary), 3f, "Switch or removal lost temporary barrier");

        void Verify(float shield, float temporary, float permanent, float hull)
        {
            Near(ship.CurrentShieldPoints, shield, "Damage order: shield");
            Near(ship.GetBarrier(ShipBarrierType.Temporary), temporary, "Damage order: temporary barrier");
            Near(ship.GetBarrier(ShipBarrierType.Permanent), permanent, "Damage order: permanent barrier");
            Near(ship.CurrentHealthPoints, hull, "Damage order: hull");
        }
    }

    public static void ShipBarrierCheckpoint()
    {
        using var b = new BuffFixture();
        var first = b.ships[0];
        var second = b.ships[1];
        first.AddBarrier(ShipBarrierType.Temporary, 3f);
        first.AddBarrier(ShipBarrierType.Permanent, 5f);
        second.AddBarrier(ShipBarrierType.Temporary, 7f);
        second.AddBarrier(ShipBarrierType.Permanent, 9f);
        b.select.SwitchShip();
        Check(b.f.checkpoint.Capture(b.Snapshot()), "Could not persist barriers");
        b.f.saves.Flush();
        var saves = new SaveManager(b.f.root);
        var restoredRun = new InfiniteRunService(b.f.config, b.f.generator, new TemplateInfiniteWaveSource(b.f.config));
        using var recovery = b.f.CreateCheckpoint(saves, new PlayerResourceWallet(b.f.resources, saves), restoredRun, new TeamSave());
        Check(recovery.TryPrepareContinue(), "Could not load barriers from disk");
        var state = recovery.PendingResume.player;
        first.RemoveBarrier(ShipBarrierType.Permanent, float.MaxValue);
        second.RemoveBarrier(ShipBarrierType.Temporary, float.MaxValue);
        for (int i = 0; i < 2; i++)
        {
            Check(b.player.RestoreRunState(state) && b.player.CurrentShip == second, "Barrier checkpoint restore failed");
            Near(first.GetBarrier(ShipBarrierType.Temporary), 3f, "First temporary checkpoint");
            Near(first.GetBarrier(ShipBarrierType.Permanent), 5f, "First permanent checkpoint");
            Near(second.GetBarrier(ShipBarrierType.Temporary), 7f, "Second temporary checkpoint");
            Near(second.GetBarrier(ShipBarrierType.Permanent), 9f, "Second permanent checkpoint");
        }

        var legacy = b.Snapshot();
        legacy.player.barrierMaximum = 6f;
        legacy.player.barrierHealth = 4f;
        foreach (var ship in legacy.player.ships)
        {
            ship.temporaryBarrier = ship.permanentBarrier = 0f;
            ship.extraHealth = 1f;
        }
        Check(b.f.checkpoint.Capture(legacy) && b.f.checkpoint.TryPrepareContinue(), "Legacy barrier checkpoint rejected");
        for (int i = 0; i < 2; i++)
        {
            Check(b.player.RestoreRunState(b.f.checkpoint.PendingResume.player), "Legacy barrier restore failed");
            Near(first.GetBarrier(ShipBarrierType.Temporary), 1f, "Legacy shared pool duplicated");
            Near(second.GetBarrier(ShipBarrierType.Temporary), 5f, "Legacy shared pool not transferred to active ship");
            Near(second.GetBarrier(ShipBarrierType.Permanent), 0f, "Legacy barrier became permanent");
        }

        for (int wave = 0; wave < b.f.run.Current.level.waves.Count; wave++)
            Check(b.f.run.TryCompleteWave(1, wave), "Could not complete barrier test battle");
        b.f.run.EnterBetweenLevels();
        first.RemoveBarrier(ShipBarrierType.Temporary, float.MaxValue);
        second.RemoveBarrier(ShipBarrierType.Temporary, float.MaxValue);
        Check(b.f.checkpoint.Capture(b.Snapshot()), "Battle boundary did not save");
        second.AddBarrier(ShipBarrierType.Permanent, 11f);
        Check(b.f.checkpoint.Capture(b.Snapshot()), "Between-battle barrier reward did not save");
        var boundary = b.f.checkpoint.Read();
        Near(boundary.player.ships[1].permanentBarrier, 11f, "Settled victory dropped the new barrier reward");
        Near(boundary.player.ships[1].temporaryBarrier, 0f, "Settled victory restored the temporary barrier");
    }

    public static void DamageResponseLevelsAndRewards()
    {
        using var b = new BuffFixture();
        Check(b.buffs.Catalog.TryGet(ShieldDischargeRunBuff.Key, out var discharge), "Missing Shield Discharge");
        Check(b.buffs.Catalog.TryGet(GlassCannonRunBuff.Key, out var glass), "Missing Glass Cannon");
        var config = b.f.Asset<InfiniteMapConfig>();
        config.infiniteMode = b.f.config;
        config.resourceWeight = .01f;
        config.blueprintWeight = config.firstAnomalyChance = config.lastAnomalyChance = 0f;
        config.rewardTiers = new[]
        {
            new InfiniteMapRewardTier(ContentRarity.Rare, 1f, new Vector2Int(1, 1), default, default, discharge.Id),
            new InfiniteMapRewardTier(ContentRarity.Epic, 1f, new Vector2Int(1, 1), default, default, glass.Id)
        };
        var baseRadius = b.ships[0].HealthDamageProjectileClearRadius;
        b.Grant(discharge.Id);
        Check(b.buffs.CanOffer(discharge) && b.buffs.GetLevel(discharge.Id) == 1, "Level I was not upgradeable");
        Near(b.ships[0].HealthDamageProjectileClearRadius, baseRadius, "Level I clear radius");
        Check(discharge.OfferDescription(1) != b.buffs.Describe(discharge), "Level II lacked a separate description");
        b.Grant(discharge.Id);
        b.Grant(glass.Id);
        Check(!b.buffs.CanOffer(discharge) && !b.buffs.TryGrant(discharge.Id, out _)
            && !b.buffs.CanOffer(glass) && !b.buffs.TryGrant(glass.Id, out _), "Capped reward was still available");
        Near(b.ships[0].HealthDamageProjectileClearRadius, baseRadius * 1.3f, "Level II clear radius");

        var fresh = InfiniteMapGenerator.Generate(config, 53);
        var capped = InfiniteMapGenerator.Generate(config, 53, null, null, b.f.run.Current.runBuffs);
        Check(fresh.nodes.Any(n => n.reward?.type == InfiniteMapRewardType.RunBuff)
            && capped.nodes.All(n => n.reward?.type != InfiniteMapRewardType.RunBuff), "Map pool did not exclude capped rewards");

        var snapshot = JsonUtility.FromJson<WaveCheckpointData>(JsonUtility.ToJson(b.Snapshot()));
        Check(b.f.checkpoint.IsValid(snapshot) && b.f.run.TryRestore(snapshot.infinite, out _), "Level II snapshot rejected");
        b.buffs.BindTeam(b.player);
        b.buffs.BindTeam(b.player);
        Check(b.buffs.GetLevel(discharge.Id) == 2, "Level II was lost on restore");
        Near(b.ships[0].HealthDamageProjectileClearRadius, baseRadius * 1.3f, "Radius compounded on restore");
    }

    public static void GlassCannonCheckpointAndFightBoundaries()
    {
        using var b = new BuffFixture();
        b.Grant(GlassCannonRunBuff.Key);
        b.Grant("kinetic-damage");
        var first = b.ships[0];
        var second = b.ships[1];
        var go = b.f.Go("Weapon damage probe");
        var shot = go.AddComponent<Projectile>();
        shot.Awake();
        shot.Init(new ProjectileParams { damage = 10f, direction = Vector3.up },
            new ProjectileRuntimeConfig { damageType = EnemyDamageType.Kinetick }, first, isWeaponProjectile: true);
        var manager = new DealDamageManager();
        var target = new AnomalyDamageProbe();
        float typed = first.GetRunOutgoingDamageMultiplier(EnemyDamageType.Kinetick);
        manager.DealDamage(target, shot);
        Near(target.Damage, 13f * typed, "Starting weapon bonus");
        manager.DealDamage(target, first, 10f, EnemyDamageType.Kinetick);
        Near(target.Damage, 10f * typed, "Ability damage inherited weapon bonus");
        manager.DealDebuffDamage(target, first, 10f, EnemyDamageType.Kinetick);
        Near(target.Damage, 13f * typed, "Weapon damage over time did not inherit the bonus");

        Check(first.TryTakeConfiguredDamage(1f), "Shield damage did not apply");
        manager.DealDamage(target, shot);
        Near(target.Damage, 13f * typed, "Shield damage flipped Glass Cannon");
        first.SetShieldPoints(0);
        Set(first, "damageInvulnerableUntil", -1f);
        Check(first.TryTakeConfiguredDamage(1f), "Hull damage did not apply");
        manager.DealDamage(target, shot);
        Near(target.Damage, 9f * typed, "Hull damage did not replace bonus");
        first.HealHealth(10f);
        b.select.SwitchShip();
        Near(Multiplier(second), 1.3f, "Second ship inherited the penalty");
        Near(Multiplier(first), .9f, "Healing or switching reset the penalty");

        var snapshot = JsonUtility.FromJson<WaveCheckpointData>(JsonUtility.ToJson(b.Snapshot()));
        Check(b.f.checkpoint.IsValid(snapshot), "Glass Cannon checkpoint rejected");
        first.Dying();
        Check(b.select.ReviveDefeatedShips() == 1, "Test revival failed");
        Near(Multiplier(first), .9f, "Revival reset the penalty");
        for (int i = 0; i < 2; i++)
        {
            Check(b.f.run.TryRestore(snapshot.infinite, out _) && b.player.RestoreRunState(snapshot.player),
                "Glass Cannon restore failed");
            b.buffs.BindTeam(b.player);
            Near(Multiplier(first), .9f, "Restored penalty lost or compounded");
            Near(Multiplier(second), 1.3f, "Restored bonus lost or compounded");
        }
        var level = b.f.run.Current.level;
        for (int i = 0; i < level.waves.Count; i++)
        {
            Near(Multiplier(first), .9f, "Wave boundary reset the penalty");
            Check(b.f.run.TryCompleteWave(level.levelIndex, i), "Advance wave");
        }
        b.f.run.EnterBetweenLevels();
        Check(b.f.run.TryPrepareNextLevel(out string reason), reason);
        Near(Multiplier(first), 1.3f, "New battle did not restore the bonus");
        b.f.run.Finish(false);
        Near(Multiplier(first), 1f, "Run end retained weapon damage");

        static float Multiplier(ParentShip ship) => (float)typeof(ParentShip)
            .GetProperty("RunWeaponDamageMultiplier", Fields).GetValue(ship);
    }

    public static IEnumerator ShieldDischargeHitsAndAnomaly()
    {
        using var world = new World("Infinite hull clear test", WorldFlags.Game);
        using var b = new BuffFixture();
        var ship = b.ships[0];
        ship.transform.position = new Vector3(200f, 200f, 0f);
        var registry = b.f.Go("Shield discharge registry").AddComponent<EnemyProjectileCollisionRegistry>();
        registry.BindPerformanceWorld(world, b.player);
        Set(ship, "enemyProjectileCollisionRegistry", registry);
        var setProtection = typeof(EnemyProjectileCollisionRegistry).GetMethod("SetAnomalyProjectileProtection", Fields);
        float radius = Field<float>(ship, "healthDamageProjectileClearRadius");
        LevelLoader.SelectLevel(b.f.config.environment);
        Near(ship.HealthDamageProjectileClearRadius, radius, "Classic hull clear radius changed");
        Hit(shield: true);
        Near(Field<float>(ship, "damageInvulnerableUntil") - Time.time, .5f, "Classic shield hit protection changed");
        LevelLoader.SelectInfinite(b.f.config.environment, 1);
        Near(ship.HealthDamageProjectileClearRadius, radius * 1.5f, "Infinite hull clear radius");
        var near = Bullet(radius * .9f);
        var beyondBase = Bullet(radius * 1.15f);
        var beyondUpgradedShield = Bullet(radius * 1.4f);
        var beyondUpgradedHull = Bullet(radius * 2f);
        var native = Bullet(radius * .7f, indestructible: true);
        Physics2D.SyncTransforms();

        Hit(shield: true);
        Check(near.gameObject.activeSelf, "Shield cleared before the buff");
        Check(!ship.IsDamageInvulnerable, "Infinite shield hit opened an invulnerability window");
        b.Grant(ShieldDischargeRunBuff.Key);
        Hit(shield: true);
        Check(!near.gameObject.activeSelf && beyondBase.gameObject.activeSelf, "Level I shield clear radius incorrect");
        b.Grant(ShieldDischargeRunBuff.Key);
        var ecsNormal = EcsProjectile(radius * 1.6f);
        var ecsFragile = EcsProjectile(radius * 1.6f, EnemyProjectileCharacteristic.Fragile);
        var ecsRed = EcsProjectile(radius * .7f, EnemyProjectileCharacteristic.Indestructible);
        var ecsLaser = EcsProjectile(radius * 1.6f);
        world.EntityManager.AddComponentData(ecsLaser, new EnemyLaserState
        {
            Start = new float2(ship.transform.position.x + radius * 1.6f, ship.transform.position.y),
            Direction = new float2(0f, 1f), Length = 5f, Width = .05f
        });
        float beforeHit = ship.CurrentHealthPoints;
        bool repeatHit = true;
        void RepeatHit(float _) => repeatHit = ship.TryTakeDamage(1f);
        ship.OnHealthChanged += RepeatHit;
        Hit(shield: false);
        ship.OnHealthChanged -= RepeatHit;
        Near(ship.CurrentHealthPoints, beforeHit - 1f, "Repeated hull damage");
        Near(Field<float>(ship, "damageInvulnerableUntil") - Time.time, 5f, "Infinite hull protection duration");
        Check(!repeatHit && !ship.TryTakePeriodicDamage(1f), "Hull protection allowed another hit");
        Check(!beyondBase.gameObject.activeSelf && !beyondUpgradedShield.gameObject.activeSelf
            && beyondUpgradedHull.gameObject.activeSelf && native.gameObject.activeSelf,
            "Infinite hull clear misclassified projectiles");
        Check(Resolution(ecsNormal) == EnemyProjectileResolutionKind.Expired
            && Resolution(ecsFragile) == EnemyProjectileResolutionKind.Expired
            && Resolution(ecsRed) == EnemyProjectileResolutionKind.None
            && Resolution(ecsLaser) == EnemyProjectileResolutionKind.None,
            "Infinite hull clear changed ECS restrictions");
        float previousScale = Time.timeScale;
        try
        {
            Time.timeScale = 4f;
            float expiry = Field<float>(ship, "damageInvulnerableUntil");
            while (Time.time < expiry)
            {
                Check(!ship.TryTakeDamage(1f), "Hull protection ended early");
                yield return null;
            }
            Check(ship.TryTakeDamage(1f), "Damage was still blocked after five seconds");
            Near(ship.CurrentHealthPoints, beforeHit - 2f, "Next hull hit did not remove HP");
            Near(Field<float>(ship, "damageInvulnerableUntil") - Time.time, 5f, "Next hull hit did not restart protection");
        }
        finally { Time.timeScale = previousScale; }

        var upgraded = Bullet(radius * 1.15f);
        Physics2D.SyncTransforms();
        setProtection.Invoke(registry, new object[] { true });
        Hit(shield: true);
        Check(upgraded.gameObject.activeSelf, "Shield discharge bypassed Indestructible Projectiles");
        setProtection.Invoke(registry, new object[] { false });
        Hit(shield: true);
        Check(!upgraded.gameObject.activeSelf, "Level II shield clear did not reach its extra radius");
        yield return null;

        EnemyProjectileResolutionKind Resolution(Entity projectile)
            => world.EntityManager.GetComponentData<EnemyProjectileResolution>(projectile).Kind;

        Entity EcsProjectile(float distance, EnemyProjectileCharacteristic type = EnemyProjectileCharacteristic.Normal)
        {
            var entityManager = world.EntityManager;
            var projectile = entityManager.CreateEntity(typeof(EnemyProjectileStaticData),
                typeof(LocalTransform), typeof(EnemyProjectileResolution));
            Vector3 position = ship.transform.position + Vector3.right * distance;
            entityManager.SetComponentData(projectile, LocalTransform.FromPosition(position.x, position.y, position.z));
            entityManager.SetComponentData(projectile, new EnemyProjectileStaticData { Characteristic = type });
            return projectile;
        }

        EnemyBullet Bullet(float distance, bool indestructible = false)
        {
            var go = b.f.Go("Shield discharge bullet");
            go.transform.position = ship.transform.position + Vector3.right * distance;
            go.AddComponent<CircleCollider2D>().radius = .05f;
            var bullet = go.AddComponent<EnemyBullet>();
            if (indestructible)
            {
                var authoring = go.AddComponent<EnemyProjectileAuthoring>();
                Set(authoring, "characteristic", EnemyProjectileCharacteristic.Indestructible);
            }
            go.SetActive(true);
            typeof(EnemyProjectile).GetMethod("BindProjectileRegistry", Fields).Invoke(bullet, new object[] { registry });
            return bullet;
        }

        void Hit(bool shield)
        {
            ship.SetShieldPoints(shield ? 2f : 0f);
            Set(ship, "damageInvulnerableUntil", -1f);
            Check(ship.TryTakeConfiguredDamage(1f), "Incoming damage was rejected");
        }
    }
}

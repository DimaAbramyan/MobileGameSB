using System;
using System.Collections;
using System.Linq;
using UnityEngine;

public static partial class InfiniteModeRegression
{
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
        using var b = new BuffFixture();
        var ship = b.ships[0];
        ship.transform.position = new Vector3(200f, 200f, 0f);
        var registry = b.f.Go("Shield discharge registry").AddComponent<EnemyProjectileCollisionRegistry>();
        Set(ship, "enemyProjectileCollisionRegistry", registry);
        var setProtection = typeof(EnemyProjectileCollisionRegistry).GetMethod("SetAnomalyProjectileProtection", Fields);
        float radius = ship.HealthDamageProjectileClearRadius;
        var near = Bullet(radius * .9f);
        var beyondBase = Bullet(radius * 1.15f);
        var beyondUpgraded = Bullet(radius * 1.4f);
        var native = Bullet(radius * .7f, indestructible: true);
        Physics2D.SyncTransforms();

        Hit(shield: true);
        Check(near.gameObject.activeSelf, "Shield cleared before the buff");
        b.Grant(ShieldDischargeRunBuff.Key);
        Hit(shield: true);
        Check(!near.gameObject.activeSelf && beyondBase.gameObject.activeSelf, "Level I shield clear radius incorrect");
        b.Grant(ShieldDischargeRunBuff.Key);
        Hit(shield: false);
        Check(!beyondBase.gameObject.activeSelf && beyondUpgraded.gameObject.activeSelf && native.gameObject.activeSelf,
            "Level II hull clear misclassified in-range projectiles");
        var upgraded = Bullet(radius * 1.15f);
        Physics2D.SyncTransforms();
        setProtection.Invoke(registry, new object[] { true });
        Hit(shield: true);
        Check(upgraded.gameObject.activeSelf, "Shield discharge bypassed Indestructible Projectiles");
        setProtection.Invoke(registry, new object[] { false });
        Hit(shield: true);
        Check(!upgraded.gameObject.activeSelf, "Level II shield clear did not reach its extra radius");
        yield return null;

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

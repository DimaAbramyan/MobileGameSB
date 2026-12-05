using System;
using System.Collections.Generic;
using UnityEngine;

public class DealDamageManager
{
    [Zenject.Inject] private EnemyDebuffController enemyDebuffController;

    public event Action<DamageNumberRequest> DamageApplied;

    public void ShowDodge(Vector3 worldPosition)
    {
        DamageApplied?.Invoke(new DamageNumberRequest(worldPosition, 0f, 0f,
            text: RunBuffLocale.IsRussian ? "Уклонение" : "Dodge"));
    }

    public EnemyDamageResult DealDamage(
        iDamagable target,
        Projectile projectile)
    {
        if (projectile == null)
            return EnemyDamageResult.None;

        if (target is IProjectileDamageReceiver receiver)
        {
            if (!receiver.CanReceiveProjectileDamage(projectile))
                return EnemyDamageResult.None;

            // Resonance stores incoming energy. The actual shockwave is scaled when it hits.
            bool storesEnergy = receiver is ResonanceSphereProjectile;
            float damage = storesEnergy ? projectile.GetDamage() : projectile.ScaleImpactDamage(projectile.GetDamage());
            damage = ModifyOutgoingDamage(projectile.Owner, projectile.DamageType, damage);
            if (!storesEnergy && projectile.Owner != null) damage *= projectile.Owner.RunBarrierDamageMultiplier;

            receiver.ReceiveProjectileDamage(projectile, damage);
            return EnemyDamageResult.None;
        }

        EnemyDamageResult result = DealDamageInternal(
            target,
            projectile.Owner,
            projectile.ScaleImpactDamage(projectile.GetDamage()),
            projectile.DamageType,
            false,
            projectile.transform.position);

        ApplyEnemyDebuffs(
            result,
            target,
            projectile.Owner,
              projectile.EnemyDebuffs,
              projectile.DamageDistanceMultiplier);

        return result;
    }

    public EnemyDamageResult DealDamage(
        iDamagable target,
        ParentShip owner,
        float damage)
    {
        return DealDamage(target, owner, damage, EnemyDamageType.Default);
    }

    public EnemyDamageResult DealDamage(
        iDamagable target,
        ParentShip owner,
        float damage,
        EnemyDamageType damageType)
    {
        return DealDamage(target, owner, damage, damageType, false);
    }

    public EnemyDamageResult DealDamage(
        iDamagable target,
        ParentShip owner,
        float damage,
        EnemyDamageType damageType,
        bool bypassesEnemyShield)
    {
        return DealDamageInternal(
            target,
            owner,
            damage,
            damageType,
            bypassesEnemyShield,
            null);
    }

    public EnemyDamageResult DealDamage(
        iDamagable target,
        ParentShip owner,
        float damage,
        EnemyDamageType damageType,
        bool bypassesEnemyShield,
        Vector3 impactPosition)
    {
        return DealDamageInternal(
            target,
            owner,
            damage,
            damageType,
            bypassesEnemyShield,
            impactPosition);
    }

    /// <summary>
    /// Used by the Entity-projectile bridge after it resolves its compact
    /// DebuffSetId back to the designer-configured applications.
    /// </summary>
    public EnemyDamageResult DealDamage(
        iDamagable target,
        ParentShip owner,
        float damage,
        EnemyDamageType damageType,
        bool bypassesEnemyShield,
        Vector3 impactPosition,
        IReadOnlyList<EnemyDebuffApplication> debuffs,
        float heatMultiplier = 1f)
    {
        EnemyDamageResult result = DealDamageInternal(
            target,
            owner,
            damage,
            damageType,
            bypassesEnemyShield,
            impactPosition);
        ApplyEnemyDebuffs(result, target, owner, debuffs, heatMultiplier);
        return result;
    }

    public EnemyDamageResult DealDebuffDamage(
        iDamagable target,
        ParentShip owner,
        float damage,
        EnemyDamageType damageType,
        bool damageShieldFirst = false)
    {
        // Enemy damage-over-time and heat reactions use the weapon owner recorded by the debuff.
        return DealDamageInternal(target, owner, damage * (owner != null ? owner.RunWeaponDamageMultiplier : 1f),
            damageType, !damageShieldFirst, null, damageShieldFirst);
    }

    private EnemyDamageResult DealDamageInternal(
        iDamagable target,
        ParentShip owner,
        float damage,
        EnemyDamageType damageType,
        bool bypassesEnemyShield,
        Vector3? impactPosition,
        bool forceShieldFirst = false)
    {
        if (target == null)
            return EnemyDamageResult.None;

        float damageBeforeModifier = damage;
        damage = ModifyOutgoingDamage(owner, damageType, damage);
        if (owner != null) damage *= owner.RunBarrierDamageMultiplier;

        if (damage <= 0f)
            return EnemyDamageResult.None;

        if (target is Enemy enemy)
        {
            EnemyDamageResult result = enemy.ApplyManagedDamage(
                damage,
                damageType,
                bypassesEnemyShield,
                forceShieldFirst, this, damageBeforeModifier);
            if (owner != null && result.DidDamageHull)
                owner.NotifyDamageDealt(result.HullDamage);

            return result;
        }

        target.TakeDamage(damage);
        if (owner != null)
            owner.NotifyDamageDealt(damage);

        return EnemyDamageResult.None;
    }

    internal void NotifyDamageApplied(Enemy enemy, EnemyDamageResult result, float originalDamage)
    {
        if (enemy == null || !result.DidDamage) return;
        DamageApplied?.Invoke(new DamageNumberRequest(enemy.DamageNumberCenter, result.TotalDamage,
            CalculateDamageModifierPercent(originalDamage, result.TotalDamage), enemy.GetInstanceID(), enemy));
    }

    public float ModifyOutgoingDamage(ParentShip owner, EnemyDamageType damageType, float damage)
    {
        if (owner?.PassiveAbility is IOutgoingDamageModifier modifier)
            damage = modifier.ModifyOutgoingDamage(damageType, damage);
        return owner != null ? damage * owner.GetRunOutgoingDamageMultiplier(damageType) : damage;
    }

    private static float CalculateDamageModifierPercent(
        float originalDamage,
        float actualDamage)
    {
        if (originalDamage <= Mathf.Epsilon)
            return 0f;

        return (actualDamage / originalDamage - 1f) * 100f;
    }

    private void ApplyEnemyDebuffs(
        EnemyDamageResult result,
        iDamagable target,
        ParentShip owner,
        IReadOnlyList<EnemyDebuffApplication> debuffs,
        float heatMultiplier = 1f)
    {
        if (!result.DidDamageHull
            || target is not Enemy enemy
            || enemyDebuffController == null
            || debuffs == null)
        {
            return;
        }

        for (int index = 0; index < debuffs.Count; index++)
        {
            EnemyDebuffApplication application = debuffs[index];
            if (application == null)
                continue;
            float multiplier = application.Debuff is EnemyHeatDebuffConfig
                ? Mathf.Max(0f, heatMultiplier) : 1f;
            enemyDebuffController.Apply(enemy, application.Debuff,
                application.AmountPerHit * multiplier, owner);
        }
    }

    public EnemyDamageResult DealDamage(
        iDamagable target,
        ParentShip owner,
        float damage,
        bool bypassesEnemyShield)
    {
        return DealDamage(
            target,
            owner,
            damage,
            EnemyDamageType.Default,
            bypassesEnemyShield);
    }
}

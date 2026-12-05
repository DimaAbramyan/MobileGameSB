using System;
using UnityEngine;

[Serializable]
public sealed class ReversalRunBuff : RunBuffDefinition
{
    internal override bool SupportsReforgeRemoval => true;
    public const string Key = "reversal";
    [SerializeField] private ProjectileData projectile;
    [SerializeField, Min(.01f)] private float damage = 2f;
    [SerializeField, Min(.01f)] private float speed = 9f;
    [SerializeField, Min(.01f)] private float range = 12f;
    [SerializeField, Min(.01f)] private float turnDegreesPerSecond = 540f;
    public ReversalRunBuff() : base(Key, "Reversal", "") { }
    public override ContentRarity Rarity => ContentRarity.Legendary;
    internal override int HardLevelLimit => 1;
    public override string DisplayName => RunBuffLocale.IsRussian ? "Обращение" : base.DisplayName;
    public override string Description => RunBuffLocale.IsRussian
        ? $"Уничтоженные вами вражеские снаряды становятся союзными самонаводящимися снарядами. Базовый урон: {damage:0.##}."
        : $"Enemy projectiles you destroy become friendly homing projectiles. Base damage: {damage:0.##}.";
    public override bool IsConfigured => base.IsConfigured && Positive(damage) && Positive(speed)
        && Positive(range) && Positive(turnDegreesPerSecond);
    private static bool Positive(float value) => float.IsFinite(value) && value > 0f;
    public override bool CanOffer(ActiveAbility ability) => projectile != null && projectile.UsesEntities
        && projectile.DeliveryType == ProjectileDeliveryType.Projectile
        && projectile.TryGetContract(out ProjectileHomingContract _)
        && projectile.TryGetContract(out ProjectileContactContract contact)
        && contact.ContactMode == ProjectileContactMode.DamageAndDestroy
        && !projectile.TryGetContract(out ProjectileExplosionContract _)
        && !projectile.TryGetContract(out SpawnSecondaryProjectileContract _);
    public override bool TryGrant(RunBuffGrantContext context, RunBuffProgress progress, out string reason)
    {
        reason = CanOffer(null) ? null : "Reversal requires a homing ECS projectile.";
        return reason == null;
    }
    public override void Accumulate(RunBuffProgress progress, ref RunBuffModifiers modifiers)
        => modifiers.Reversal = this;

    internal void Spawn(PlayerProjectileEcsSpawner spawner, System.Collections.Generic.List<Vector3> positions, ParentShip owner)
        => spawner.SpawnReversal(projectile, positions, owner, damage, speed, range, turnDegreesPerSecond);
}

[Serializable]
public sealed class LensDistortionRunBuff : RunBuffDefinition
{
    internal override bool SupportsReforgeRemoval => true;
    public const string Key = "lens-distortion";
    [SerializeField, Range(1f, 89f)] private float sideAngle = 28f;
    [SerializeField, Range(1, 8)] private int maximumReflections = 2;
    [SerializeField, Range(.01f, 1f)] private float damageMultiplier = .75f;
    public LensDistortionRunBuff() : base(Key, "Lens Distortion", "") { }
    public override ContentRarity Rarity => ContentRarity.Epic;
    internal override int HardLevelLimit => 1;
    public override bool RequiresLaserWeapon => true;
    public override string DisplayName => RunBuffLocale.IsRussian ? "Расстройка линзы" : base.DisplayName;
    public override string Description => RunBuffLocale.IsRussian
        ? $"Лазер выпускает два отражающихся боковых луча. Каждый из трёх лучей наносит {damageMultiplier * 100f:0.##}% исходного урона."
        : $"Laser weapons add two reflecting side beams. Each of the three beams deals {damageMultiplier * 100f:0.##}% of normal damage.";
    public override bool IsConfigured => base.IsConfigured && sideAngle >= 1f && sideAngle <= 89f
        && maximumReflections is >= 1 and <= 8 && damageMultiplier >= .01f && damageMultiplier <= 1f;
    public override bool TryGrant(RunBuffGrantContext context, RunBuffProgress progress, out string reason)
    {
        reason = null;
        return true;
    }
    public override void Accumulate(RunBuffProgress progress, ref RunBuffModifiers modifiers)
    {
        modifiers.LensSideAngle = sideAngle;
        modifiers.LensReflections = maximumReflections;
        modifiers.LensDamageMultiplier = damageMultiplier;
    }
}

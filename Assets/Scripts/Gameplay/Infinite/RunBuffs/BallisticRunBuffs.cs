using System;
using UnityEngine;

[Serializable]
public sealed class BallisticAcceleratorRunBuff : RunBuffDefinition
{
    public const string Key = "ballistic-accelerator";
    [SerializeField, Min(0f)] private float speedBonusPerLevel = .04f;
    [SerializeField, Min(0f)] private float rangeBonusPerLevel = .04f;

    public BallisticAcceleratorRunBuff() : base(Key, "Ballistic Accelerator", "") { }
    public override string DisplayName => RunBuffLocale.IsRussian ? "Баллистический ускоритель" : base.DisplayName;
    public override string Description => Describe(1);
    public override string ActiveDescription(RunBuffProgress progress, long completedLevels) => Describe(progress.level);
    private string Describe(int level) => RunBuffLocale.IsRussian
        ? $"{AdditiveRunBuff.Bonus(speedBonusPerLevel * level)} к скорости снарядов, {AdditiveRunBuff.Bonus(rangeBonusPerLevel * level)} к дальности оружия."
        : $"{AdditiveRunBuff.Bonus(speedBonusPerLevel * level)} projectile speed, {AdditiveRunBuff.Bonus(rangeBonusPerLevel * level)} weapon reach.";
    public override bool IsConfigured => base.IsConfigured && ValidBonus(speedBonusPerLevel) && ValidBonus(rangeBonusPerLevel);
    public override bool TryGrant(RunBuffGrantContext context, RunBuffProgress progress, out string reason)
    { reason = null; return true; }
    public override void Accumulate(RunBuffProgress progress, ref RunBuffModifiers modifiers)
    {
        modifiers.ProjectileSpeed *= 1f + speedBonusPerLevel * progress.level;
        modifiers.WeaponRange *= 1f + rangeBonusPerLevel * progress.level;
    }

    internal static bool ValidBonus(float bonus) => float.IsFinite(bonus) && bonus >= 0f;
}

[Serializable]
public sealed class IncreasedCaliberRunBuff : RunBuffDefinition
{
    public const string Key = "increased-caliber";
    [SerializeField, Min(0f)] private float sizeBonusPerLevel = .05f;
    [SerializeField, Min(0f)] private float radiusBonusPerLevel = .05f;

    public IncreasedCaliberRunBuff() : base(Key, "Increased Caliber", "") { }
    public override string DisplayName => RunBuffLocale.IsRussian ? "Увеличенный калибр" : base.DisplayName;
    public override string Description => Describe(1);
    public override string ActiveDescription(RunBuffProgress progress, long completedLevels) => Describe(progress.level);
    private string Describe(int level) => RunBuffLocale.IsRussian
        ? $"{AdditiveRunBuff.Bonus(sizeBonusPerLevel * level)} к размеру снарядов, {AdditiveRunBuff.Bonus(radiusBonusPerLevel * level)} к радиусу или ширине поражения."
        : $"{AdditiveRunBuff.Bonus(sizeBonusPerLevel * level)} projectile size, {AdditiveRunBuff.Bonus(radiusBonusPerLevel * level)} damage radius or width.";
    public override bool IsConfigured => base.IsConfigured && BallisticAcceleratorRunBuff.ValidBonus(sizeBonusPerLevel)
        && BallisticAcceleratorRunBuff.ValidBonus(radiusBonusPerLevel);
    public override bool TryGrant(RunBuffGrantContext context, RunBuffProgress progress, out string reason)
    { reason = null; return true; }
    public override void Accumulate(RunBuffProgress progress, ref RunBuffModifiers modifiers)
    {
        modifiers.ProjectileSize *= 1f + sizeBonusPerLevel * progress.level;
        modifiers.DamageRadius *= 1f + radiusBonusPerLevel * progress.level;
    }
}

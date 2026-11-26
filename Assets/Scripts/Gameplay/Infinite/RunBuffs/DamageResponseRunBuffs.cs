using System;
using UnityEngine;

[Serializable]
public sealed class ShieldDischargeRunBuff : RunBuffDefinition
{
    public const string Key = "shield-discharge";
    [SerializeField, Min(1f)] private float upgradedRadiusMultiplier = 1.3f;

    public ShieldDischargeRunBuff() : base(Key, "Shield Discharge", "", 2) { }
    public override ContentRarity Rarity => ContentRarity.Rare;
    internal override int HardLevelLimit => 2;
    public override bool IsConfigured => base.IsConfigured && RunBuffLocale.ValidMultiplier(upgradedRadiusMultiplier);
    public override string DisplayName => RunBuffLocale.IsRussian ? "Разряд щита" : base.DisplayName;
    public override string Description => DescribeLevel(1);
    public override string ActiveDescription(RunBuffProgress progress, long completedLevels) => DescribeLevel(progress.level);
    public override string OfferDescription(int currentLevel) => DescribeLevel(currentLevel + 1);

    public override bool TryGrant(RunBuffGrantContext context, RunBuffProgress progress, out string reason)
    {
        reason = null;
        return true;
    }

    public override void Accumulate(RunBuffProgress progress, ref RunBuffModifiers modifiers)
    {
        modifiers.ClearProjectilesOnShieldDamage = true;
        if (progress.level >= 2) modifiers.HitProjectileClearRadius *= upgradedRadiusMultiplier;
    }

    private string DescribeLevel(int level)
    {
        if (level < 2)
            return RunBuffLocale.IsRussian
                ? "I. Потеря щита запускает очистку ближайших снарядов, как при потере здоровья корпуса."
                : "I. Losing shield points clears nearby projectiles as hull damage does.";
        float increase = (upgradedRadiusMultiplier - 1f) * 100f;
        return RunBuffLocale.IsRussian
            ? $"II. Очистка срабатывает при потере щита или корпуса. Радиус увеличен на {increase:0.##}%."
            : $"II. Shield and hull damage clear nearby projectiles in a {increase:0.##}% larger radius.";
    }
}

[Serializable]
public sealed class GlassCannonRunBuff : RunBuffDefinition
{
    public const string Key = "glass-cannon";
    [SerializeField, Min(1f)] private float intactDamageMultiplier = 1.3f;
    [SerializeField, Range(.01f, 1f)] private float damagedDamageMultiplier = .9f;

    public GlassCannonRunBuff() : base(Key, "Glass Cannon", "") { }
    public override ContentRarity Rarity => ContentRarity.Epic;
    internal override int HardLevelLimit => 1;
    public override string DisplayName => RunBuffLocale.IsRussian ? "Стеклянная пушка" : base.DisplayName;
    public override bool IsConfigured => base.IsConfigured && RunBuffLocale.ValidMultiplier(intactDamageMultiplier)
        && damagedDamageMultiplier >= .01f && damagedDamageMultiplier <= 1f;
    public override string Description
    {
        get
        {
            float bonus = (intactDamageMultiplier - 1f) * 100f;
            float penalty = (1f - damagedDamageMultiplier) * 100f;
            return RunBuffLocale.IsRussian
                ? $"В начале боя у каждого корабля +{bonus:0.##}% к урону оружия. Первая потеря здоровья корпуса заменяет бонус на −{penalty:0.##}% до конца боя."
                : $"Each ship starts battle with +{bonus:0.##}% weapon damage. Its first hull damage replaces this with −{penalty:0.##}% until battle ends.";
        }
    }

    public override bool TryGrant(RunBuffGrantContext context, RunBuffProgress progress, out string reason)
    {
        reason = null;
        return true;
    }

    public override void Accumulate(RunBuffProgress progress, ref RunBuffModifiers modifiers)
    {
        modifiers.HasGlassCannon = true;
        modifiers.IntactWeaponDamage *= intactDamageMultiplier;
        modifiers.DamagedWeaponDamage *= damagedDamageMultiplier;
    }
}

using System;
using UnityEngine;

[Serializable]
public abstract class MultiplicativeRunBuff : RunBuffDefinition
{
    internal override bool SupportsReforgeRemoval => true;
    [SerializeField, Min(1f)] protected float multiplier;
    protected MultiplicativeRunBuff(string id, string name, float multiplier, int maximumLevel)
        : base(id, name, "", maximumLevel) { this.multiplier = multiplier; }
    public override ContentRarity Rarity => ContentRarity.Rare;
    public override bool IsConfigured => base.IsConfigured && float.IsFinite(multiplier) && multiplier >= 1f;
    protected float Power(int level) => Mathf.Pow(multiplier, level);
    protected abstract string DescribeBonus(string bonus);
    public override string Description => DescribeBonus(AdditiveRunBuff.Bonus(multiplier - 1f));
    public override string ActiveDescription(RunBuffProgress progress, long completedLevels)
        => DescribeBonus(AdditiveRunBuff.Bonus(Power(progress.level) - 1f));
    public override bool TryGrant(RunBuffGrantContext context, RunBuffProgress progress, out string reason)
    { reason = null; return true; }
}

[Serializable]
public sealed class KineticDamageRunBuff : AdditiveRunBuff
{
    public KineticDamageRunBuff() : base("kinetic-damage", "Kinetic Damage", .05f) { }
    public override string DisplayName => RunBuffLocale.IsRussian ? "Кинетический урон" : base.DisplayName;
    protected override string DescribeBonus(string bonus) => RunBuffLocale.IsRussian
        ? $"{bonus} к исходящему кинетическому урону." : $"{bonus} outgoing kinetic damage.";
    public override void Accumulate(RunBuffProgress progress, ref RunBuffModifiers modifiers) => modifiers.KineticDamage *= Factor(progress.level);
}

[Serializable]
public sealed class PlasmaDamageRunBuff : AdditiveRunBuff
{
    public PlasmaDamageRunBuff() : base("plasma-damage", "Plasma Damage", .05f) { }
    public override string DisplayName => RunBuffLocale.IsRussian ? "Плазменный урон" : base.DisplayName;
    protected override string DescribeBonus(string bonus) => RunBuffLocale.IsRussian
        ? $"{bonus} к исходящему плазменному урону." : $"{bonus} outgoing plasma damage.";
    public override void Accumulate(RunBuffProgress progress, ref RunBuffModifiers modifiers) => modifiers.PlasmaDamage *= Factor(progress.level);
}

[Serializable]
public sealed class HullRegenerationRunBuff : MultiplicativeRunBuff
{
    [SerializeField, Min(1f)] private float maximumRecoveryMultiplier = 3f;
    public HullRegenerationRunBuff() : base("hull-regeneration", "Hull Regeneration", 1.25f, 5) { }
    public override bool IsConfigured => base.IsConfigured && RunBuffLocale.ValidMultiplier(maximumRecoveryMultiplier);
    public override string DisplayName => RunBuffLocale.IsRussian ? "Восстановление корпуса" : base.DisplayName;
    protected override string DescribeBonus(string bonus) => RunBuffLocale.IsRussian
        ? $"{bonus} к скорости восстановления корпуса неактивного корабля. Предел ×{maximumRecoveryMultiplier:0.##}."
        : $"{bonus} reserve ship hull recovery speed, capped at ×{maximumRecoveryMultiplier:0.##}.";
    public override string ActiveDescription(RunBuffProgress progress, long completedLevels)
        => DescribeBonus(AdditiveRunBuff.Bonus(Mathf.Min(maximumRecoveryMultiplier, Power(progress.level)) - 1f));
    public override void Accumulate(RunBuffProgress progress, ref RunBuffModifiers modifiers)
        => modifiers.HullRegeneration *= Mathf.Min(maximumRecoveryMultiplier, Power(progress.level));
}

[Serializable]
public sealed class ShieldRegenerationRunBuff : MultiplicativeRunBuff
{
    public ShieldRegenerationRunBuff() : base("shield-regeneration", "Shield Regeneration", 1.15f, 5) { }
    public override string DisplayName => RunBuffLocale.IsRussian ? "Восстановление щита" : base.DisplayName;
    protected override string DescribeBonus(string bonus) => RunBuffLocale.IsRussian
        ? $"{bonus} к скорости восстановления щита." : $"{bonus} shield recovery speed.";
    public override void Accumulate(RunBuffProgress progress, ref RunBuffModifiers modifiers) => modifiers.ShieldRegeneration *= Power(progress.level);
}

[Serializable]
public sealed class PickupRadiusRunBuff : AdditiveRunBuff
{
    public PickupRadiusRunBuff() : base("pickup-radius", "Pickup Radius", .08f) { }
    public override string DisplayName => RunBuffLocale.IsRussian ? "Радиус сбора" : base.DisplayName;
    protected override string DescribeBonus(string bonus) => RunBuffLocale.IsRussian
        ? $"{bonus} к радиусу притягивания и сбора предметов." : $"{bonus} pickup and attraction radius.";
    public override void Accumulate(RunBuffProgress progress, ref RunBuffModifiers modifiers) => modifiers.PickupRadius *= Factor(progress.level);
}

[Serializable]
public sealed class MetalBonusRunBuff : MultiplicativeRunBuff
{
    public MetalBonusRunBuff() : base("metal-bonus", "Metal Bonus", 1.1f, 5) { }
    public override string DisplayName => RunBuffLocale.IsRussian ? "Бонус металла" : base.DisplayName;
    protected override string DescribeBonus(string bonus) => RunBuffLocale.IsRussian
        ? $"{bonus} металла при подборе. Дробный остаток переносится."
        : $"{bonus} metal from pickups. Fractional metal carries over.";
    public override void Accumulate(RunBuffProgress progress, ref RunBuffModifiers modifiers)
    {
        // Decimal exponentiation avoids 1.1f's binary error turning 10 × 0.1 into <1.
        decimal result = 1m, factor = (decimal)multiplier;
        int power = progress.level;
        checked
        {
            while (power > 0)
            {
                if ((power & 1) != 0) result *= factor;
                power >>= 1;
                if (power > 0) factor *= factor;
            }
            modifiers.MetalPickup *= result;
        }
    }
}

[Serializable]
public sealed class HullUpgradeRunBuff : RunBuffDefinition
{
    [SerializeField, Min(.01f)] private float healthPerGrant = 1f;
    public HullUpgradeRunBuff() : base("hull-upgrade", "Hull Upgrade", "", 5) { }
    public override ContentRarity Rarity => ContentRarity.Rare;
    public override UnityEngine.Localization.LocalizedString ShipTargetDescription => ShipSelection.Text("hullMax", healthPerGrant);
    public override string DisplayName => RunBuffLocale.IsRussian ? "Улучшение корпуса" : base.DisplayName;
    public override string Description => RunBuffLocale.IsRussian
        ? $"+{healthPerGrant:0.##} к максимальному здоровью случайного корабля."
        : $"+{healthPerGrant:0.##} maximum hull for a random ship.";
    public override string ActiveDescription(RunBuffProgress progress, long completedLevels) => RunBuffLocale.IsRussian
        ? $"Здоровье по кораблям: +{progress.hullBySlot[0]:0.##} / +{progress.hullBySlot[1]:0.##}."
        : $"Hull by ship: +{progress.hullBySlot[0]:0.##} / +{progress.hullBySlot[1]:0.##}.";
    public override bool IsConfigured => base.IsConfigured && float.IsFinite(healthPerGrant) && healthPerGrant > 0f;
    public override bool TryGrant(RunBuffGrantContext context, RunBuffProgress progress, out string reason)
    {
        reason = "Hull Upgrade requires the two initialized team slots.";
        if (!context.HasTeam && context.SelectedSlot < 0) return false;
        progress.hullBySlot ??= new float[2];
        progress.hullBySlot[context.NextTeamSlot()] += healthPerGrant;
        reason = null; return true;
    }
    public override bool Validate(RunBuffProgress progress) => progress.remainingRevives == 0
        && progress.shieldBySlot[0] == 0f && progress.shieldBySlot[1] == 0f && progress.hullBySlot?.Length == 2
        && Mathf.Approximately(progress.hullBySlot[0] + progress.hullBySlot[1], healthPerGrant * progress.level);
}

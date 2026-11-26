using System;
using UnityEngine;

[Serializable]
public sealed class ExtraChargeRunBuff : RunBuffDefinition
{
    public const string Key = "extra-charge";
    [SerializeField, Min(1)] private int chargesPerGrant = 1;
    public ExtraChargeRunBuff() : base(Key, "Extra Charge", "", 3) { }
    public override ContentRarity Rarity => ContentRarity.Rare;
    public override string DisplayName => RunBuffLocale.IsRussian ? "Дополнительный заряд" : base.DisplayName;
    public override string Description => DescribeCharges(chargesPerGrant);
    public override string ActiveDescription(RunBuffProgress progress, long completedLevels)
        => DescribeCharges(chargesPerGrant * progress.level);
    private static string DescribeCharges(int charges) => RunBuffLocale.IsRussian
        ? $"+{charges} к текущему и максимальному запасу зарядов активных способностей."
        : $"+{charges} current and maximum charges for charge-based active abilities.";
    public override bool IsConfigured => base.IsConfigured && chargesPerGrant > 0;
    public override bool CanOffer(ActiveAbility ability) => ability != null && ability.AbilityMode == UltimateAbilityMode.Charges;
    internal override bool CanOffer(ActiveAbility ability, RunBuffState state)
        => ability != null && (CanOffer(ability) || (state?.GetLevel(OverclockRunBuff.Key) ?? 0) > 0);
    public override bool TryGrant(RunBuffGrantContext context, RunBuffProgress progress, out string reason)
    { reason = null; return true; }
    public override void Accumulate(RunBuffProgress progress, ref RunBuffModifiers modifiers)
        => modifiers.AbilityCharges = checked(modifiers.AbilityCharges + chargesPerGrant * progress.level);
}

[Serializable]
public sealed class AbilityDamageRunBuff : AdditiveRunBuff
{
    public const string Key = "ability-damage";
    public AbilityDamageRunBuff() : base(Key, "Ability Damage", .08f) { }
    public override string DisplayName => RunBuffLocale.IsRussian ? "Урон способностей" : base.DisplayName;
    protected override string DescribeBonus(string bonus) => RunBuffLocale.IsRussian
        ? $"{bonus} к урону активных способностей."
        : $"{bonus} active ability damage.";
    public override bool CanOffer(ActiveAbility ability) => ability != null && ability.DealsActiveAbilityDamage;
    public override void Accumulate(RunBuffProgress progress, ref RunBuffModifiers modifiers)
        => modifiers.AbilityDamage *= Factor(progress.level);
}

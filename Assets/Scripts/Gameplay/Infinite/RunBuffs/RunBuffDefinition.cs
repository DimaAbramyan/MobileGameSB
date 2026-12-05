using System;
using UnityEngine;

// Inline designer data in InfiniteModeConfig. Extend with another serializable definition;
// the manager only grants, validates and projects definitions, without an effect-type switch.
[Serializable]
public abstract class RunBuffDefinition
{
    [SerializeField] private string id;
    [SerializeField] private string displayName;
    [SerializeField, TextArea] private string description;
    [SerializeField, Min(1), Tooltip("Reward level cap. Common buffs ignore this field. One-off mechanics retain their hard cap.")]
    private int maximumLevel;
    [SerializeField] private Sprite icon;
    public Sprite Icon => icon;
    public string Id => id;
    public virtual string DisplayName => displayName;
    public virtual string Description => description;
    protected RunBuffDefinition(string id, string name, string description, int maximumLevel = 1)
    { this.id = id; displayName = name; this.description = description; this.maximumLevel = maximumLevel; }
    public virtual bool IsConfigured => !string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(displayName);
    public virtual string ActiveDescription(RunBuffProgress progress, long completedLevels) => Description;
    public virtual bool CanOffer(ActiveAbility ability) => true;
    internal virtual bool CanOffer(ActiveAbility ability, RunBuffState state) => CanOffer(ability);
    public virtual bool SupportsMode(BattleMode mode) => true;
    public virtual bool RequiresTwoShips => false;
    public virtual bool RequiresLaserWeapon => false;
    public virtual ContentRarity Rarity => ContentRarity.Common;
    internal virtual int HardLevelLimit => int.MaxValue;
    public virtual int MaximumLevel => Rarity == ContentRarity.Common ? int.MaxValue : Mathf.Clamp(maximumLevel, 1, HardLevelLimit);
    public virtual string OfferDescription(int currentLevel) => Description;
    public virtual UnityEngine.Localization.LocalizedString ShipTargetDescription => null;
    public virtual bool CanTargetShip(ParentShip ship) => ship != null && !ship.IsDestroyed;
    internal virtual bool SupportsReforgeRemoval => false;
    public abstract bool TryGrant(RunBuffGrantContext context, RunBuffProgress progress, out string reason);
    public virtual void Accumulate(RunBuffProgress progress, ref RunBuffModifiers modifiers) { }
    public virtual bool Validate(RunBuffProgress progress) => progress.remainingRevives == 0
        && progress.shieldBySlot[0] == 0f && progress.shieldBySlot[1] == 0f && progress.HasNoHullBonus;
}

[Serializable]
public abstract class AdditiveRunBuff : RunBuffDefinition
{
    internal override bool SupportsReforgeRemoval => true;
    [SerializeField, Min(0f)] private float bonusPerLevel;

    protected AdditiveRunBuff(string id, string name, float bonusPerLevel) : base(id, name, "")
        => this.bonusPerLevel = bonusPerLevel;

    public override bool IsConfigured => base.IsConfigured && float.IsFinite(bonusPerLevel) && bonusPerLevel >= 0f;
    protected float Factor(int level) => 1f + bonusPerLevel * level;
    protected abstract string DescribeBonus(string bonus);
    public override string Description => DescribeBonus(Bonus(bonusPerLevel));
    public override string ActiveDescription(RunBuffProgress progress, long completedLevels)
        => DescribeBonus(Bonus(bonusPerLevel * progress.level));
    internal static string Bonus(float fraction) => $"+{fraction * 100f:0.##}%";
    public override bool TryGrant(RunBuffGrantContext context, RunBuffProgress progress, out string reason)
    { reason = null; return true; }
}

[Serializable]
public sealed class AbilityCooldownRunBuff : AdditiveRunBuff
{
    public const string Key = "ability-cooldown";
    // Kept for translating remaining cooldowns in older wave checkpoints.
    [SerializeField, HideInInspector] private float multiplier = .9f;
    internal float LegacyCooldownFactor(int level) => Mathf.Pow(multiplier, level);
    public AbilityCooldownRunBuff() : base(Key, "Ability Cooldown", .025f) { }
    public override string DisplayName => RunBuffLocale.IsRussian ? "Перезарядка способностей" : base.DisplayName;
    protected override string DescribeBonus(string bonus) => RunBuffLocale.IsRussian
        ? $"{bonus} к скорости восстановления активных способностей."
        : $"{bonus} active ability recovery speed.";
    public override void Accumulate(RunBuffProgress progress, ref RunBuffModifiers modifiers)
        => modifiers.AbilityCooldown /= Factor(progress.level);
}

[Serializable]
public sealed class FireRateRunBuff : AdditiveRunBuff
{
    public FireRateRunBuff() : base("fire-rate", "Fire Rate", .04f) { }
    public override string DisplayName => RunBuffLocale.IsRussian ? "Скорострельность" : base.DisplayName;
    protected override string DescribeBonus(string bonus) => RunBuffLocale.IsRussian
        ? $"{bonus} к скорострельности оружия." : $"{bonus} weapon fire rate.";
    public override void Accumulate(RunBuffProgress progress, ref RunBuffModifiers modifiers)
        => modifiers.FireRate *= Factor(progress.level);
}

[Serializable]
public sealed class SecondChanceRunBuff : RunBuffDefinition
{
    [SerializeField, Min(1)] private int chargesPerGrant = 1;
    public SecondChanceRunBuff() : base("second-chance", "Second Chance", "", 2) { }
    public override ContentRarity Rarity => ContentRarity.Epic;
    public override string DisplayName => RunBuffLocale.IsRussian ? "Второй шанс" : base.DisplayName;
    public override string Description => RunBuffLocale.IsRussian
        ? $"+{chargesPerGrant} к запасу возрождений команды. Корабли возвращаются с 1 HP."
        : $"+{chargesPerGrant} team revives. Ships return with 1 HP.";
    public override string ActiveDescription(RunBuffProgress progress, long completedLevels) => RunBuffLocale.IsRussian
        ? $"Осталось возрождений: {progress.remainingRevives}." : $"Revives remaining: {progress.remainingRevives}.";
    public override bool IsConfigured => base.IsConfigured && chargesPerGrant > 0;
    public override bool TryGrant(RunBuffGrantContext context, RunBuffProgress progress, out string reason)
    {
        reason = "Revival charge limit reached.";
        if (progress.remainingRevives > int.MaxValue - chargesPerGrant) return false;
        progress.remainingRevives += chargesPerGrant;
        reason = null; return true;
    }
    public override bool Validate(RunBuffProgress progress) => progress.remainingRevives >= 0
        && progress.remainingRevives <= (long)progress.level * chargesPerGrant
        && progress.shieldBySlot[0] == 0f && progress.shieldBySlot[1] == 0f && progress.HasNoHullBonus;
}

[Serializable]
public sealed class ShieldUpgradeRunBuff : RunBuffDefinition
{
    [SerializeField, Min(0.01f)] private float shieldPerGrant = 1f;
    public ShieldUpgradeRunBuff() : base("shield-upgrade", "Shield Upgrade", "", 5) { }
    public override ContentRarity Rarity => ContentRarity.Rare;
    public override UnityEngine.Localization.LocalizedString ShipTargetDescription => ShipSelection.Text("shieldMax", shieldPerGrant);
    public override string DisplayName => RunBuffLocale.IsRussian ? "Улучшение щита" : base.DisplayName;
    public override string Description => RunBuffLocale.IsRussian
        ? $"+{shieldPerGrant:0.##} к текущему и максимальному щиту случайного корабля."
        : $"+{shieldPerGrant:0.##} current and maximum shield for a random ship.";
    public override string ActiveDescription(RunBuffProgress progress, long completedLevels) => RunBuffLocale.IsRussian
        ? $"Щиты по кораблям: +{progress.shieldBySlot[0]:0.##} / +{progress.shieldBySlot[1]:0.##}."
        : $"Shield by ship: +{progress.shieldBySlot[0]:0.##} / +{progress.shieldBySlot[1]:0.##}.";
    public override bool IsConfigured => base.IsConfigured && float.IsFinite(shieldPerGrant) && shieldPerGrant > 0f;
    public override bool TryGrant(RunBuffGrantContext context, RunBuffProgress progress, out string reason)
    {
        reason = "Shield Upgrade requires the two initialized team slots.";
        if (!context.HasTeam && context.SelectedSlot < 0) return false;
        progress.shieldBySlot[context.NextTeamSlot()] += shieldPerGrant;
        reason = null; return true;
    }
    public override bool Validate(RunBuffProgress progress) => progress.remainingRevives == 0
        && progress.HasNoHullBonus && Mathf.Approximately(progress.shieldBySlot[0] + progress.shieldBySlot[1], shieldPerGrant * progress.level);
}

using System;
using UnityEngine;

[Serializable]
public abstract class GrazingRunBuff : RunBuffDefinition
{
    protected GrazingRunBuff(string id, string name, int maximumLevel = 1)
        : base(id, name, "", maximumLevel) { }

    public override bool TryGrant(RunBuffGrantContext context, RunBuffProgress progress, out string reason)
    {
        reason = null;
        return true;
    }
}

[Serializable]
public sealed class ConcentrationRunBuff : GrazingRunBuff
{
    public const string Key = "concentration";
    [SerializeField, Min(1)] private int capacityPerLevel = 2;
    public ConcentrationRunBuff() : base(Key, "Concentration") { }
    public override string DisplayName => RunBuffLocale.IsRussian ? "Концентрация" : base.DisplayName;
    public override string Description => Describe(capacityPerLevel);
    public override string ActiveDescription(RunBuffProgress progress, long completedLevels)
        => Describe((long)capacityPerLevel * progress.level);
    private static string Describe(long amount) => RunBuffLocale.IsRussian
        ? $"+{amount} к лимиту очков Grazing." : $"+{amount} to the Grazing point limit.";
    public override bool IsConfigured => base.IsConfigured && capacityPerLevel > 0;
    public override void Accumulate(RunBuffProgress progress, ref RunBuffModifiers modifiers)
        => modifiers.GrazingCapacityBonus = (long)capacityPerLevel * progress.level;
}

[Serializable]
public sealed class EnduranceRunBuff : GrazingRunBuff
{
    public const string Key = "endurance";
    [SerializeField, Range(0f, 60f)] private float secondsPerLevel = .5f;
    public EnduranceRunBuff() : base(Key, "Endurance", 3) { }
    public override ContentRarity Rarity => ContentRarity.Rare;
    internal override int HardLevelLimit => 3;
    public override string DisplayName => RunBuffLocale.IsRussian ? "Выдержка" : base.DisplayName;
    public override string Description => Describe(secondsPerLevel);
    public override string ActiveDescription(RunBuffProgress progress, long completedLevels) => Describe(secondsPerLevel * progress.level);
    private static string Describe(float seconds) => RunBuffLocale.IsRussian
        ? $"+{seconds:0.##} с к интервалу угасания Grazing." : $"+{seconds:0.##} s to the Grazing decay interval.";
    public override bool IsConfigured => base.IsConfigured && secondsPerLevel >= 0f && secondsPerLevel <= 60f;
    public override void Accumulate(RunBuffProgress progress, ref RunBuffModifiers modifiers)
        => modifiers.GrazingDecayIntervalBonus = secondsPerLevel * progress.level;
}

[Serializable]
public sealed class PrecisionRunBuff : GrazingRunBuff
{
    public const string Key = "precision";
    [SerializeField, Range(0f, .45f)] private float reductionPerLevel = .08f;
    public PrecisionRunBuff() : base(Key, "Precision", 2) { }
    public override ContentRarity Rarity => ContentRarity.Rare;
    internal override int HardLevelLimit => 2;
    public override string DisplayName => RunBuffLocale.IsRussian ? "Точность" : base.DisplayName;
    public override string Description => Describe(reductionPerLevel);
    public override string ActiveDescription(RunBuffProgress progress, long completedLevels) => Describe(reductionPerLevel * progress.level);
    private static string Describe(float fraction) => RunBuffLocale.IsRussian
        ? $"Размер хитбокса урона: −{fraction * 100f:0.##}%." : $"Damage hitbox size: −{fraction * 100f:0.##}%.";
    public override bool IsConfigured => base.IsConfigured && reductionPerLevel >= 0f && reductionPerLevel <= .45f;
    public override void Accumulate(RunBuffProgress progress, ref RunBuffModifiers modifiers)
        => modifiers.GrazingHitboxScale = 1f - reductionPerLevel * progress.level;
}

[Serializable]
public sealed class ResonanceRunBuff : GrazingRunBuff
{
    public const string Key = "resonance";
    [SerializeField, Range(.0001f, 1f)] private float bonusPerPoint = .015f;
    public ResonanceRunBuff() : base(Key, "Resonance") { }
    public override ContentRarity Rarity => ContentRarity.Epic;
    internal override int HardLevelLimit => 1;
    public override string DisplayName => RunBuffLocale.IsRussian ? "Резонанс" : base.DisplayName;
    public override string Description => RunBuffLocale.IsRussian
        ? $"Каждое очко Grazing даёт +{bonusPerPoint * 100f:0.##}% к скорострельности оружия и скорости восстановления способности, щита и корпуса."
        : $"Each Grazing point gives +{bonusPerPoint * 100f:0.##}% weapon fire rate and ability, shield and hull recovery speed.";
    public override bool IsConfigured => base.IsConfigured && bonusPerPoint >= .0001f && bonusPerPoint <= 1f;
    public override void Accumulate(RunBuffProgress progress, ref RunBuffModifiers modifiers)
        => modifiers.GrazingBonusPerPoint = bonusPerPoint;
}

[Serializable]
public sealed class DeathDanceRunBuff : GrazingRunBuff
{
    public const string Key = "death-dance";
    [SerializeField, Min(1)] private int capacityMultiplier = 2;
    [SerializeField, Range(0f, 1f)] private float overflowEfficiency = .5f;
    public DeathDanceRunBuff() : base(Key, "Death Dance") { }
    public override ContentRarity Rarity => ContentRarity.Legendary;
    internal override int HardLevelLimit => 1;
    public override string DisplayName => RunBuffLocale.IsRussian ? "Танец смерти" : base.DisplayName;
    public override string Description => RunBuffLocale.IsRussian
        ? $"Лимит Grazing ×{capacityMultiplier} с учётом Концентрации. Очки сверх лимита сохраняются с эффективностью {overflowEfficiency * 100f:0.##}%."
        : $"Grazing limit ×{capacityMultiplier} after Concentration. Points beyond it stay active at {overflowEfficiency * 100f:0.##}% efficiency.";
    public override bool IsConfigured => base.IsConfigured && capacityMultiplier >= 1 && overflowEfficiency >= 0f && overflowEfficiency <= 1f;
    public override void Accumulate(RunBuffProgress progress, ref RunBuffModifiers modifiers)
    {
        modifiers.GrazingCapacityMultiplier = capacityMultiplier;
        modifiers.GrazingOverflow = true;
        modifiers.GrazingOverflowEfficiency = overflowEfficiency;
    }
}

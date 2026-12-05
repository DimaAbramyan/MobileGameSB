using System;
using UnityEngine;
using UnityEngine.Localization.Settings;

[Serializable]
public sealed class DevilsContractRunBuff : RunBuffDefinition
{
    public const string Key = "devils-contract";
    [SerializeField, Min(1f)] private float fireRateMultiplier = 6f;
    [SerializeField, Min(1f)] private float hullMultiplier = 6f;
    [SerializeField, Min(1f)] private float shieldMultiplier = 6f;
    [SerializeField, Min(1)] private int levelsUntilDeath = 6;

    public DevilsContractRunBuff() : base(Key, "Devil's Contract", "") { }
    public override ContentRarity Rarity => ContentRarity.Legendary;
    internal override int HardLevelLimit => 1;
    public override string DisplayName => RunBuffLocale.IsRussian ? "Контракт с дьяволом" : base.DisplayName;
    public override string Description => RunBuffLocale.IsRussian
        ? $"Скорострельность ×{fireRateMultiplier:G}, максимум корпуса ×{hullMultiplier:G}, максимум щита ×{shieldMultiplier:G}. Смерть после прохождения уровней: {levelsUntilDeath}."
        : $"Fire rate ×{fireRateMultiplier:G}, maximum hull ×{hullMultiplier:G}, maximum shield ×{shieldMultiplier:G}. Death after clearing {levelsUntilDeath} levels.";

    public override string ActiveDescription(RunBuffProgress progress, long completedLevels)
    {
        long remaining = Math.Max(0, progress.contractDeadline - completedLevels);
        return Description + (RunBuffLocale.IsRussian ? $" Осталось уровней: {remaining}." : $" Levels remaining: {remaining}.");
    }

    public override bool IsConfigured => base.IsConfigured && levelsUntilDeath > 0
        && RunBuffLocale.ValidMultiplier(fireRateMultiplier) && RunBuffLocale.ValidMultiplier(hullMultiplier)
        && RunBuffLocale.ValidMultiplier(shieldMultiplier);

    public override bool TryGrant(RunBuffGrantContext context, RunBuffProgress progress, out string reason)
    {
        reason = "Devil's Contract can only be granted once per run.";
        if (progress.level != 1 || progress.contractDeadline != 0) return false;
        reason = "The contract deadline exceeds the level limit.";
        if (context.CompletedLevels > long.MaxValue - levelsUntilDeath) return false;
        progress.contractDeadline = context.CompletedLevels + levelsUntilDeath;
        reason = null;
        return true;
    }

    public override void Accumulate(RunBuffProgress progress, ref RunBuffModifiers modifiers)
    {
        modifiers.FireRate *= fireRateMultiplier;
        modifiers.Hull *= hullMultiplier;
        modifiers.Shield *= shieldMultiplier;
    }

    public override bool Validate(RunBuffProgress progress) =>
        base.Validate(progress) && progress.level == 1 && progress.contractDeadline > 0;
}

[Serializable]
public sealed class EvasiveReflexRunBuff : RunBuffDefinition
{
    [SerializeField, Range(0f, 1f)] private float dodgeChance = .2f;
    [SerializeField, Min(1f)] private float fireRateMultiplier = 1.25f;
    [SerializeField, Min(.01f)] private float duration = 5f;

    public EvasiveReflexRunBuff() : base("evasive-reflex", "Evasive Reflex", "") { }
    public override ContentRarity Rarity => ContentRarity.Epic;
    internal override int HardLevelLimit => 1;
    public override string DisplayName => RunBuffLocale.IsRussian ? "Рефлекс уклонения" : base.DisplayName;
    public override string Description => RunBuffLocale.IsRussian
        ? $"Шанс полностью уклониться от прямого урона {dodgeChance:P0}. Уклонение даёт +{(fireRateMultiplier - 1f):P0} к скорострельности на {duration:G} с. Повтор обновляет время действия."
        : $"{dodgeChance:P0} chance to evade direct damage. Each dodge grants +{(fireRateMultiplier - 1f):P0} fire rate for {duration:G} seconds and refreshes the timer.";

    public override bool IsConfigured => base.IsConfigured && dodgeChance >= 0f && dodgeChance <= 1f
        && RunBuffLocale.ValidMultiplier(fireRateMultiplier) && float.IsFinite(duration) && duration > 0f;

    public override bool TryGrant(RunBuffGrantContext context, RunBuffProgress progress, out string reason)
    {
        reason = progress.level == 1 ? null : "Evasive Reflex does not stack.";
        return reason == null;
    }

    public override void Accumulate(RunBuffProgress progress, ref RunBuffModifiers modifiers)
    {
        modifiers.EvasionChance = dodgeChance;
        modifiers.EvasionFireRate = fireRateMultiplier;
        modifiers.EvasionDuration = duration;
    }

    public override bool Validate(RunBuffProgress progress) => base.Validate(progress) && progress.level == 1;
}

internal static class RunBuffLocale
{
    internal static bool IsRussian =>
        LocalizationSettings.SelectedLocale?.Identifier.Code.StartsWith("ru", StringComparison.OrdinalIgnoreCase) == true;
    internal static bool ValidMultiplier(float value) => float.IsFinite(value) && value >= 1f;

    internal static string Translate(string en, string ru, string de, string es, string fr, string ja, string pt, string zh)
        => LocalizationSettings.SelectedLocale?.Identifier.Code switch
        {
            "ru" => ru, "de" => de, "es" => es, "fr" => fr,
            "ja" => ja, "pt-BR" => pt, "zh-Hans" => zh, _ => en
        };
}

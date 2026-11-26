using System;
using UnityEngine;

[Serializable]
public sealed class AdventurerRunBuff : RunBuffDefinition
{
    public const string Key = "adventurer";
    [SerializeField, Range(0f, 100f)] private float percentPerAnomaly = 20f;

    public AdventurerRunBuff() : base(Key, "Adventurer", "") { }
    public override ContentRarity Rarity => ContentRarity.Epic;
    internal override int HardLevelLimit => 1;
    public override bool SupportsMode(BattleMode mode) => mode == BattleMode.Infinite;
    public override bool IsConfigured => base.IsConfigured && percentPerAnomaly >= 0f && percentPerAnomaly <= 100f;
    public override string DisplayName => RunBuffLocale.IsRussian ? "Авантюрист" : base.DisplayName;
    public override string Description => RunBuffLocale.IsRussian
        ? $"За каждую действующую аномалию вы получаете на {percentPerAnomaly:0.##}% больше металла и золота при успешном прохождении уровня."
        : $"Earn {percentPerAnomaly:0.##}% more metal and gold for each active anomaly when you clear a level.";

    public override bool TryGrant(RunBuffGrantContext context, RunBuffProgress progress, out string reason)
    {
        reason = null;
        return true;
    }

    public decimal GetBonusFraction(BattleAnomalyPlan plan)
    {
        // A valid plan already guarantees unique anomaly IDs and kinds.
        return IsConfigured && plan?.IsValid() == true
            ? (decimal)percentPerAnomaly * plan.entries.Length / 100m : 0m;
    }
}

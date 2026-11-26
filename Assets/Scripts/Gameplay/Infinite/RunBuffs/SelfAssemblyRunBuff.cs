using System;
using UnityEngine;

[Serializable]
public sealed class SelfAssemblyRunBuff : RunBuffDefinition
{
    public const string Key = "self-assembly";
    [SerializeField, Min(1)] private int firstLevelMetal = 500;
    [SerializeField, Min(1)] private int secondLevelMetal = 400;
    [SerializeField, Min(0.01f)] private float healthPerTrigger = 1f;

    public SelfAssemblyRunBuff() : base(Key, "Self-Assembly", "", 2) { }
    public override ContentRarity Rarity => ContentRarity.Epic;
    internal override int HardLevelLimit => 2;
    public override bool IsConfigured => base.IsConfigured
        && secondLevelMetal > 0 && secondLevelMetal <= firstLevelMetal
        && float.IsFinite(healthPerTrigger) && healthPerTrigger > 0f;
    public override string DisplayName => RunBuffLocale.IsRussian ? "Самосборка" : base.DisplayName;
    public override string Description => DescribeLevel(1);
    public override string OfferDescription(int currentLevel) => DescribeLevel(currentLevel + 1);
    public override string ActiveDescription(RunBuffProgress progress, long completedLevels) => DescribeLevel(progress.level);
    internal int MetalThreshold(int level) => level >= 2 ? secondLevelMetal : firstLevelMetal;
    internal float HealthPerTrigger => healthPerTrigger;

    public override bool TryGrant(RunBuffGrantContext context, RunBuffProgress progress, out string reason)
    {
        reason = null;
        return true;
    }

    private string DescribeLevel(int level)
    {
        if (level < 2)
            return RunBuffLocale.IsRussian
                ? $"I. За каждые {firstLevelMetal} ед. подобранного металла корабль получает +{healthPerTrigger:0.##} к текущему и максимальному здоровью до конца боя."
                : $"I. For every {firstLevelMetal} metal collected, the ship gains +{healthPerTrigger:0.##} current and maximum hull until the battle ends.";
        return RunBuffLocale.IsRussian
            ? $"II. Порог Самосборки снижается до {secondLevelMetal} ед. металла за +{healthPerTrigger:0.##} к текущему и максимальному здоровью."
            : $"II. Self-Assembly now requires {secondLevelMetal} metal for +{healthPerTrigger:0.##} current and maximum hull.";
    }
}

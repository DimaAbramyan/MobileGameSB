using System;
using UnityEngine;
using UnityEngine.Serialization;

[Serializable]
public sealed class SelfAssemblyRunBuff : RunBuffDefinition
{
    public const string Key = "self-assembly";
    [SerializeField, Min(1)] private int firstLevelMetal = 500;
    [SerializeField, Min(1)] private int secondLevelMetal = 400;
    [FormerlySerializedAs("healthPerTrigger")]
    [SerializeField, Min(0.01f)] private float barrierPerTrigger = 1f;

    public SelfAssemblyRunBuff() : base(Key, "Self-Assembly", "", 2) { }
    public override ContentRarity Rarity => ContentRarity.Epic;
    internal override int HardLevelLimit => 2;
    public override bool IsConfigured => base.IsConfigured
        && secondLevelMetal > 0 && secondLevelMetal <= firstLevelMetal
        && float.IsFinite(barrierPerTrigger) && barrierPerTrigger > 0f;
    public override string DisplayName => RunBuffLocale.IsRussian ? "Самосборка" : base.DisplayName;
    public override string Description => DescribeLevel(1);
    public override string OfferDescription(int currentLevel) => DescribeLevel(currentLevel + 1);
    public override string ActiveDescription(RunBuffProgress progress, long completedLevels) => DescribeLevel(progress.level);
    internal int MetalThreshold(int level) => level >= 2 ? secondLevelMetal : firstLevelMetal;
    internal float BarrierPerTrigger => barrierPerTrigger;

    public override bool TryGrant(RunBuffGrantContext context, RunBuffProgress progress, out string reason)
    {
        reason = null;
        return true;
    }

    private string DescribeLevel(int level)
    {
        string rank = level >= 2 ? "II" : "I";
        int threshold = MetalThreshold(level);
        return RunBuffLocale.IsRussian
            ? $"{rank}. За каждые {threshold} ед. подобранного металла корабль-получатель получает +{barrierPerTrigger:0.##} временного барьера. Прогресс сохраняется между боями до конца забега."
            : $"{rank}. For every {threshold} metal collected, the collecting ship gains +{barrierPerTrigger:0.##} temporary barrier. Progress carries over between battles for the rest of the run.";
    }
}

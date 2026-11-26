using System;
using UnityEngine;

[Serializable]
public sealed class OverclockRunBuff : RunBuffDefinition
{
    public const string Key = "overclock";
    [SerializeField, Min(1)] private int convertedCharges = 2;
    [SerializeField, Min(.01f)] private float activationInterval = 1f;

    public OverclockRunBuff() : base(Key, "Overclock", "") { }
    public override ContentRarity Rarity => ContentRarity.Legendary;
    internal override int HardLevelLimit => 1;
    public override string DisplayName => RunBuffLocale.IsRussian ? "Перегрузка" : base.DisplayName;
    public override string Description => RunBuffLocale.IsRussian
        ? $"Активные способности переходят на заряды. Новые системы получают {convertedCharges} заряда. Интервал между применениями — {activationInterval:0.##} с, восстановление заряда использует исходную перезарядку."
        : $"Active abilities use charges. Newly converted abilities get {convertedCharges} charges. Uses are spaced by {activationInterval:0.##} s; charge recovery uses the original cooldown.";
    public override bool IsConfigured => base.IsConfigured && convertedCharges > 0
        && float.IsFinite(activationInterval) && activationInterval >= .01f;
    public override bool TryGrant(RunBuffGrantContext context, RunBuffProgress progress, out string reason)
    {
        reason = progress.level == 1 ? null : "Overclock can only be granted once per run.";
        return reason == null;
    }
    public override bool Validate(RunBuffProgress progress) => base.Validate(progress) && progress.level == 1;
    public override void Accumulate(RunBuffProgress progress, ref RunBuffModifiers modifiers)
    {
        modifiers.OverclockCharges = convertedCharges;
        modifiers.OverclockInterval = activationInterval;
    }
}

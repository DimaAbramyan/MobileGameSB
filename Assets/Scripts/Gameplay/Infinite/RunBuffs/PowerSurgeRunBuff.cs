using System;
using UnityEngine;

[Serializable]
public sealed class PowerSurgeRunBuff : RunBuffDefinition
{
    public const string Key = "power-surge";
    [SerializeField, Min(0.01f), Tooltip("Seconds added to each other active timed pickup effect.")]
    private float extensionSeconds = 3f;

    public PowerSurgeRunBuff() : base(Key, "Power Surge", "") { }
    public override ContentRarity Rarity => ContentRarity.Rare;
    internal override int HardLevelLimit => 1;
    public override string DisplayName => RunBuffLocale.IsRussian ? "Скачок мощности" : base.DisplayName;
    public override string Description => RunBuffLocale.IsRussian
        ? $"Подбор временного боевого усиления продлевает все остальные действующие временные боевые усиления на {extensionSeconds:0.##} с."
        : $"Collecting a timed combat buff extends all other active timed combat buffs by {extensionSeconds:0.##} seconds.";
    public override bool IsConfigured => base.IsConfigured && float.IsFinite(extensionSeconds) && extensionSeconds >= 0.01f;

    public override bool TryGrant(RunBuffGrantContext context, RunBuffProgress progress, out string reason)
    {
        reason = null;
        return true;
    }

    public override void Accumulate(RunBuffProgress progress, ref RunBuffModifiers modifiers)
        => modifiers.TimedPickupExtension = extensionSeconds;
}

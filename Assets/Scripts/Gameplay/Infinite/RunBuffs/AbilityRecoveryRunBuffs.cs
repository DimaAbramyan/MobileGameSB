using System;
using UnityEngine;

[Serializable]
public sealed class OverdriveRunBuff : RunBuffDefinition
{
    internal override bool SupportsReforgeRemoval => true;
    public const string Key = "overdrive";
    [SerializeField, Min(1f)] private float fireRateMultiplier = 1.15f;

    public OverdriveRunBuff() : base(Key, "Overdrive", "") { }
    public override ContentRarity Rarity => ContentRarity.Rare;
    internal override int HardLevelLimit => 1;
    public override string DisplayName => RunBuffLocale.IsRussian ? "Р¤РѕСЂСЃР°Р¶" : base.DisplayName;
    public override string Description
    {
        get
        {
            float bonus = (fireRateMultiplier - 1f) * 100f;
            return RunBuffLocale.IsRussian
                ? $"+{bonus:0.##}% Рє СЃРєРѕСЂРѕСЃС‚СЂРµР»СЊРЅРѕСЃС‚Рё РєРѕСЂР°Р±Р»СЏ, РїРѕРєР° РІРѕСЃСЃС‚Р°РЅР°РІР»РёРІР°РµС‚СЃСЏ РµРіРѕ Р°РєС‚РёРІРЅР°СЏ СЃРїРѕСЃРѕР±РЅРѕСЃС‚СЊ РёР»Рё С…РѕС‚СЏ Р±С‹ РѕРґРёРЅ РµС‘ Р·Р°СЂСЏРґ."
                : $"+{bonus:0.##}% fire rate for a ship while its active ability or any of its charges is recovering.";
        }
    }
    public override bool IsConfigured => base.IsConfigured && RunBuffLocale.ValidMultiplier(fireRateMultiplier);
    public override bool TryGrant(RunBuffGrantContext context, RunBuffProgress progress, out string reason)
    {
        reason = null;
        return true;
    }
    public override void Accumulate(RunBuffProgress progress, ref RunBuffModifiers modifiers)
        => modifiers.OverdriveFireRate *= fireRateMultiplier;
}

[Serializable]
public sealed class EnergyExchangeRunBuff : RunBuffDefinition
{
    internal override bool SupportsReforgeRemoval => true;
    public const string Key = "energy-exchange";
    [SerializeField, Range(0f, 1f)] private float regularReduction = .2f;
    [SerializeField, Range(0f, 1f)] private float chargeReduction = .05f;

    public EnergyExchangeRunBuff() : base(Key, "Energy Exchange", "") { }
    public override ContentRarity Rarity => ContentRarity.Epic;
    internal override int HardLevelLimit => 1;
    public override bool SupportsMode(BattleMode mode) => mode == BattleMode.Infinite;
    public override bool RequiresTwoShips => true;
    public override string DisplayName => RunBuffLocale.IsRussian ? "РћР±РјРµРЅ СЌРЅРµСЂРіРёРµР№" : base.DisplayName;
    public override string Description => RunBuffLocale.IsRussian
        ? $"РЈСЃРїРµС€РЅРѕРµ РїСЂРёРјРµРЅРµРЅРёРµ СЃРїРѕСЃРѕР±РЅРѕСЃС‚Рё СЃРѕРєСЂР°С‰Р°РµС‚ РѕСЃС‚Р°РІС€РµРµСЃСЏ РІСЂРµРјСЏ РІРѕСЃСЃС‚Р°РЅРѕРІР»РµРЅРёСЏ СЃРїРѕСЃРѕР±РЅРѕСЃС‚Рё РІС‚РѕСЂРѕРіРѕ РєРѕСЂР°Р±Р»СЏ РЅР° {regularReduction * 100f:0.##}%, РёР»Рё РЅР° {chargeReduction * 100f:0.##}% РїСЂРё РїСЂРёРјРµРЅРµРЅРёРё СЃРїРѕСЃРѕР±РЅРѕСЃС‚Рё СЃ Р·Р°СЂСЏРґР°РјРё."
        : $"Using an ability reduces the other ship's remaining ability recovery by {regularReduction * 100f:0.##}%, or by {chargeReduction * 100f:0.##}% when using a charged ability.";
    public override bool IsConfigured => base.IsConfigured && IsValidReduction(regularReduction) && IsValidReduction(chargeReduction);

    internal static bool IsValidReduction(float value) => value >= 0f && value <= 1f;

    public override bool TryGrant(RunBuffGrantContext context, RunBuffProgress progress, out string reason)
    {
        reason = context.HasTeam ? null : "Energy Exchange requires two initialized ships.";
        return reason == null;
    }

    public override void Accumulate(RunBuffProgress progress, ref RunBuffModifiers modifiers)
    {
        modifiers.EnergyExchangeRegularReduction = regularReduction;
        modifiers.EnergyExchangeChargeReduction = chargeReduction;
    }
}

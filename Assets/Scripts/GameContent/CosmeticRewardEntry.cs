using System;
using System.Collections.Generic;
using UnityEngine;

public enum CosmeticRewardMode { Fixed, Random }
public enum CosmeticRewardPolicy { FirstClear, EveryCompletion }
[Flags] public enum CosmeticRarities { Common = 1, Rare = 2, Epic = 4, Legendary = 8, All = 15 }
public enum CosmeticRewardIssue { None, AlreadyOwned, EmptyPool, InvalidConfiguration, NotFirstClear, ChanceMiss, ServiceUnavailable }

[Serializable] public sealed class CosmeticRarityWeights
{
    [Min(.001f)] public float common = 1, rare = 1, epic = 1, legendary = 1;
    public float Get(ContentRarity rarity) => rarity switch
    { ContentRarity.Rare => rare, ContentRarity.Epic => epic, ContentRarity.Legendary => legendary, _ => common };
}

[Serializable] public sealed class CosmeticRewardEntry
{
    public CosmeticRewardMode mode;
    public CosmeticRewardPolicy policy;
    [Tooltip("Stable cosmetic Content ID selected from the cosmetic catalog.")]
    public string contentId;
    public CosmeticType type;
    public CosmeticRarities allowedRarities = CosmeticRarities.All;
    public CosmeticRarityWeights rarityWeights = new();
    [Min(1)] public int count = 1;
    [Range(0, 1), Tooltip("Chance of this reward entry. Independent of rarity weights; 1 guarantees a roll.")]
    public float chance = 1;
    public bool Allows(ContentRarity rarity) => (allowedRarities & (CosmeticRarities)(1 << (int)rarity)) != 0;
    public bool IsValid
    {
        get
        {
            if (!Enum.IsDefined(typeof(CosmeticRewardMode), mode) || !Enum.IsDefined(typeof(CosmeticRewardPolicy), policy)
                || !float.IsFinite(chance) || chance < 0 || chance > 1 || count < 1 || count > 100) return false;
            if (mode == CosmeticRewardMode.Fixed) return !string.IsNullOrWhiteSpace(contentId);
            if (!Enum.IsDefined(typeof(CosmeticType), type) || allowedRarities == 0
                || (allowedRarities & ~CosmeticRarities.All) != 0 || rarityWeights == null) return false;
            for (int i = 0; i < 4; i++)
                if (Allows((ContentRarity)i) && (!float.IsFinite(rarityWeights.Get((ContentRarity)i))
                    || rarityWeights.Get((ContentRarity)i) < .001f || rarityWeights.Get((ContentRarity)i) > 1000000)) return false;
            return true;
        }
    }
}

[Serializable] public sealed class CosmeticAward
{
    public string contentId, displayName;
    public CosmeticType type;
    public ContentRarity rarity;
}
[Serializable] public sealed class CosmeticEntryResult
{
    public int entryIndex, granted;
    public CosmeticRewardIssue issue;
}
[Serializable] public sealed class CosmeticRewardReceipt
{
    public string rewardId;
    public List<CosmeticAward> awards = new();
    public List<CosmeticEntryResult> entries = new();
}

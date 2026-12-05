using System;
using UnityEngine;

[Serializable]
public sealed class InfiniteMerchantSettings
{
    [Range(0, 64)] public int offerCount = 4;
    [Range(1, 64)] public int reforgeChoiceCount = 3;
    public InfiniteMerchantRarity[] rarities =
    {
        new(ContentRarity.Common, 60, 35, 25, 10, 25),
        new(ContentRarity.Rare, 27, 55, 40, 15, 40),
        new(ContentRarity.Epic, 10, 85, 65, 20, 60),
        new(ContentRarity.Legendary, 3, 125, 95, 25, 85)
    };
    [Tooltip("Stable IDs from the Run Buff Catalog. Empty allows all eligible enhancements.")]
    public string[] allowedOfferIds = Array.Empty<string>();
    public string[] excludedOfferIds = Array.Empty<string>();
    [Tooltip("Additional exclusions from reforge sources. Stateful effects must also support safe removal in code.")]
    public string[] excludedReforgeIds = Array.Empty<string>();
    public InfiniteMerchantServiceSettings repair = new(12, 8);
    public InfiniteMerchantServiceSettings barrier = new(25, 2);
    public InfiniteMerchantServiceSettings upgrade = new(0, 1);
    public InfiniteMerchantServiceSettings reforge = new(0, 1);
    public InfiniteMerchantServiceSettings refresh = new(20, 1);
    public Sprite defaultBuffIcon;
    public InfiniteMerchantView view;
    public InfiniteMerchantCardView productCard;
    public InfiniteMerchantCardView serviceCard;

    internal InfiniteMerchantRarity Get(ContentRarity rarity)
        => Array.Find(rarities ?? Array.Empty<InfiniteMerchantRarity>(), item => item != null && item.rarity == rarity);

    internal bool AllowsOffer(string id) =>
        (allowedOfferIds == null || allowedOfferIds.Length == 0 || Array.IndexOf(allowedOfferIds, id) >= 0)
        && (excludedOfferIds == null || Array.IndexOf(excludedOfferIds, id) < 0);

    internal bool IsValid()
    {
        if (offerCount is < 0 or > 64 || reforgeChoiceCount is < 1 or > 64 || rarities == null
            || repair?.IsValid != true || barrier?.IsValid != true || upgrade?.IsValid != true
            || reforge?.IsValid != true || refresh?.IsValid != true) return false;
        var seen = new System.Collections.Generic.HashSet<ContentRarity>();
        foreach (var item in rarities)
            if (item == null || !Enum.IsDefined(typeof(ContentRarity), item.rarity) || !seen.Add(item.rarity)
                || !float.IsFinite(item.weight) || item.weight < 0 || item.offerPrice < 0
                || item.upgradeBase < 0 || item.upgradePerRank < 0 || item.reforgePrice < 0) return false;
        return true;
    }
}

[Serializable]
public sealed class InfiniteMerchantRarity
{
    public ContentRarity rarity;
    [Min(0)] public float weight;
    [Min(0)] public int offerPrice, upgradeBase, upgradePerRank, reforgePrice;
    public InfiniteMerchantRarity(ContentRarity rarity, float weight, int offerPrice,
        int upgradeBase, int upgradePerRank, int reforgePrice)
    {
        this.rarity = rarity;
        this.weight = weight;
        this.offerPrice = offerPrice;
        this.upgradeBase = upgradeBase;
        this.upgradePerRank = upgradePerRank;
        this.reforgePrice = reforgePrice;
    }
}

[Serializable]
public sealed class InfiniteMerchantServiceSettings
{
    public bool enabled = true;
    [Min(0)] public int price;
    [Min(0)] public int limit;
    public InfiniteMerchantServiceSettings(int price, int limit) { this.price = price; this.limit = limit; }
    internal bool IsValid => price >= 0 && limit >= 0;
    internal int Available => enabled ? limit : 0;
}

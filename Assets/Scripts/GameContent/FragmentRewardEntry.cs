using System;
using System.Collections.Generic;
using UnityEngine;

public enum FragmentSelectionMode { Random, Wishlist }
public enum FragmentRarity { Any = -1, Common = 0, Rare = 1, Epic = 2, Legendary = 3 }
public enum FragmentWishlistFallback { RandomSameRarity, Skip }
public enum FragmentRewardIssue { None, InvalidConfiguration, NoEligibleItems, NoMatchingWishlist, ReadOnly, ServiceUnavailable }

[Serializable]
public sealed class FragmentRewardEntry
{
    public FragmentSelectionMode selectionMode;
    public FragmentRarity rarity = FragmentRarity.Any;
    [Min(0)] public int amount;
    public FragmentWishlistFallback wishlistFallback = FragmentWishlistFallback.RandomSameRarity;
    public bool IsValid => amount >= 0 && Enum.IsDefined(typeof(FragmentSelectionMode), selectionMode)
        && Enum.IsDefined(typeof(FragmentRarity), rarity) && Enum.IsDefined(typeof(FragmentWishlistFallback), wishlistFallback);
}
[Serializable]
public sealed class ContentFragmentBalance
{
    public string contentId;
    public ContentRarity rarity;
    public int amount;
}
[Serializable]
public sealed class FragmentEntryResult
{
    public int entryIndex, requested, granted;
    public bool usedFallback;
    public FragmentRewardIssue issue;
}
[Serializable]
public sealed class FragmentRewardReceipt
{
    public string rewardId;
    public List<ContentFragmentBalance> awards = new();
    public List<FragmentEntryResult> entries = new();
}

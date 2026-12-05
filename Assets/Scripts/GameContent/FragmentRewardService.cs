using System;
using System.Collections.Generic;

// Resolves any source's reward entries. The caller can include this in a larger profile transaction.
public sealed class FragmentRewardService
{
    [Zenject.InjectOptional] private Game.Infrastructure.Analytics.GameplayAnalytics analytics;
    private readonly SaveManager saves;
    private readonly ContentCatalogService catalog;
    private readonly Func<int, int> next;
    [Zenject.Inject]
    public FragmentRewardService(SaveManager saves, ContentCatalogService catalog)
        : this(saves, catalog, new Random().Next) { }
    public FragmentRewardService(SaveManager saves, ContentCatalogService catalog, Func<int, int> next)
    { this.saves = saves; this.catalog = catalog; this.next = next; }
    public SaveManager Persistence => saves;
    public SavePersistenceStatus PersistenceStatus => saves.PersistenceStatus;

    public FragmentRewardReceipt Grant(string rewardId, IReadOnlyList<FragmentRewardEntry> entries)
    {
        if (string.IsNullOrWhiteSpace(rewardId)) throw new ArgumentException("A stable reward ID is required.", nameof(rewardId));
        if (PersistenceStatus == SavePersistenceStatus.ReadOnly)
            return Failure(rewardId, FragmentRewardIssue.ReadOnly);
        FragmentRewardReceipt result = null;
        bool fresh = false;
        saves.UpdateProfile(data =>
        {
            fresh = !data.progression.content.fragmentRewards.Exists(x => x.rewardId == rewardId);
            result = ApplyToProfile(data, rewardId, entries);
        });
        if (fresh) ReportGranted(result, "direct");
        return result; // PendingRetry means accepted in memory, not a reason to grant again.
    }
    internal FragmentRewardReceipt ApplyToProfile(PlayerSaveData data, string rewardId, IReadOnlyList<FragmentRewardEntry> entries)
    {
        var content = data.progression.content;
        foreach (var old in content.fragmentRewards)
            if (old.rewardId == rewardId) return old;
        var receipt = new FragmentRewardReceipt { rewardId = rewardId };
        if (entries != null)
            for (int i = 0; i < entries.Count; i++) Resolve(data, entries[i], i, receipt);
        content.fragmentRewards.Add(receipt);
        return receipt;
    }
    internal void ReportGranted(FragmentRewardReceipt receipt, string source)
        => analytics?.FragmentsGranted(receipt, source, PersistenceStatus);
    private void Resolve(PlayerSaveData data, FragmentRewardEntry entry, int index, FragmentRewardReceipt receipt)
    {
        var result = new FragmentEntryResult { entryIndex = index, requested = entry?.amount ?? 0 };
        receipt.entries.Add(result);
        if (entry == null || !entry.IsValid) { result.issue = FragmentRewardIssue.InvalidConfiguration; return; }
        for (int n = 0; n < entry.amount; n++)
        {
            var pool = Eligible(data, entry.rarity);
            if (pool.Count == 0) { result.issue = FragmentRewardIssue.NoEligibleItems; break; }
            if (entry.selectionMode == FragmentSelectionMode.Wishlist)
            {
                var wished = pool.FindAll(item => data.progression.content.wishlistIds.Contains(item.Id));
                if (wished.Count > 0) pool = wished;
                else if (entry.wishlistFallback == FragmentWishlistFallback.Skip)
                { result.issue = FragmentRewardIssue.NoMatchingWishlist; break; }
                else result.usedFallback = true;
            }
            var chosen = pool[next(pool.Count)];
            GetOrCreateBalance(data.progression.content, chosen).amount++;
            var award = receipt.awards.Find(x => x.contentId == chosen.Id && x.rarity == chosen.Rarity);
            if (award == null)
            { award = new ContentFragmentBalance { contentId = chosen.Id, rarity = chosen.Rarity }; receipt.awards.Add(award); }
            award.amount++;
            result.granted++;
        }
    }
    private List<CraftContentDefinition> Eligible(PlayerSaveData data, FragmentRarity rarity)
    {
        var list = new List<CraftContentDefinition>(); var seen = new HashSet<string>();
        void Add(CraftContentDefinition item)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.Id) || !seen.Add(item.Id)
                || !Enum.IsDefined(typeof(ContentRarity), item.Rarity) || item.IsStarterUnlocked
                || item.FragmentUnlockCost <= 0 || (rarity != FragmentRarity.Any && (int)item.Rarity != (int)rarity)) return;
            if (data.progression.content.entries.Exists(x => x.contentId == item.Id && x.isOwned)) return;
            if ((FindBalance(data.progression.content, item.Id, item.Rarity)?.amount ?? 0) >= item.FragmentUnlockCost) return;
            list.Add(item);
        }
        foreach (var item in catalog.Hulls) Add(item);
        foreach (var item in catalog.Weapons) Add(item);
        return list;
    }
    internal static bool TryGrantBlueprint(ContentProgressSaveData data, CraftContentDefinition item)
    {
        if (item == null || item.IsStarterUnlocked || item.FragmentUnlockCost <= 0
            || data.entries.Exists(entry => entry.contentId == item.Id && entry.isOwned)) return false;
        var balance = GetOrCreateBalance(data, item);
        if (balance.amount >= item.FragmentUnlockCost) return false;
        balance.amount = item.FragmentUnlockCost;
        return true;
    }

    private static ContentFragmentBalance GetOrCreateBalance(ContentProgressSaveData data, CraftContentDefinition item)
    {
        var balance = FindBalance(data, item.Id, item.Rarity);
        if (balance != null) return balance;
        balance = new ContentFragmentBalance { contentId = item.Id, rarity = item.Rarity };
        data.fragments.Add(balance);
        return balance;
    }

    public static ContentFragmentBalance FindBalance(ContentProgressSaveData data, string id, ContentRarity rarity)
        => data.fragments.Find(x => x.contentId == id && x.rarity == rarity);
    public static FragmentRewardReceipt Failure(string id, FragmentRewardIssue issue)
        => new() { rewardId = id, entries = new List<FragmentEntryResult> { new() { issue = issue } } };
}

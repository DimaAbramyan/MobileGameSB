using System;
using System.Collections.Generic;

// Ownership lives in the same profile and transaction as completion currencies/fragments.
public sealed class CosmeticService
{
    private readonly SaveManager saves;
    private readonly List<CosmeticItem> items;
    private readonly Dictionary<string, CosmeticItem> byId = new(StringComparer.Ordinal);
    private readonly Func<double> random;
    public CosmeticCatalog Catalog { get; }
    public SaveManager Persistence => saves;
    public SavePersistenceStatus PersistenceStatus => saves.PersistenceStatus;
    public IReadOnlyList<CosmeticItem> Items => items;
    public event Action Changed;
    [Zenject.Inject]
    public CosmeticService(SaveManager saves, CosmeticCatalog catalog) : this(saves, catalog, new Random().NextDouble) { }
    public CosmeticService(SaveManager saves, CosmeticCatalog catalog, Func<double> random)
    {
        this.saves = saves ?? throw new ArgumentNullException(nameof(saves));
        Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        this.random = random ?? throw new ArgumentNullException(nameof(random));
        items = catalog.ReadItems();
        foreach (var item in items)
        {
            if (string.IsNullOrWhiteSpace(item.LocalId) || !Enum.IsDefined(typeof(ContentRarity), item.Rarity)
                || byId.ContainsKey(item.ContentId)) throw new ArgumentException("Invalid cosmetic catalog ID: " + item.ContentId);
            byId.Add(item.ContentId, item);
        }
    }
    public bool TryGet(string contentId, out CosmeticItem item) => byId.TryGetValue(contentId ?? "", out item);
    public bool TryGet(CosmeticType type, string localId, out CosmeticItem item) => TryGet(CosmeticItem.Key(type, localId), out item);
    public bool IsOwned(CosmeticItem item) => TryGet(item.ContentId, out var registered)
        && (!registered.RequiresUnlock || saves.ReadProgression().content.unlockedCosmeticIds.Contains(registered.ContentId));
    public bool CanEquip(CosmeticType type, string localId)
        => TryGet(type, localId, out var item) && IsOwned(item);
    public bool ValidateLoadout(ShipTrailSettings trail, ShipSurfaceSettings surface, ShipPatternSettings paint, out string error)
    {
        foreach (var pair in new[] { (CosmeticType.Trail, trail?.styleId ?? "none"),
            (CosmeticType.Material, surface?.materialId ?? "matte"), (CosmeticType.Paint, paint?.patternId ?? "none") })
            if (!CanEquip(pair.Item1, pair.Item2))
            { error = $"Cosmetic {pair.Item1} '{pair.Item2}' is locked or missing."; return false; }
        error = null; return true;
    }
    public void NotifyChanged() => Changed?.Invoke();

    internal CosmeticRewardReceipt ApplyToProfile(PlayerSaveData data, string rewardId,
        IReadOnlyList<CosmeticRewardEntry> entries, bool firstClear)
    {
        var content = data.progression.content;
        var previous = content.cosmeticRewards.Find(x => x.rewardId == rewardId);
        if (previous != null) return previous;
        var receipt = new CosmeticRewardReceipt { rewardId = rewardId };
        if (entries != null)
            for (int i = 0; i < entries.Count; i++) Resolve(data, entries[i], i, firstClear, receipt);
        content.cosmeticRewards.Add(receipt);
        return receipt;
    }
    private void Resolve(PlayerSaveData data, CosmeticRewardEntry entry, int index, bool firstClear, CosmeticRewardReceipt receipt)
    {
        var result = new CosmeticEntryResult { entryIndex = index }; receipt.entries.Add(result);
        if (entry == null || !entry.IsValid) { result.issue = CosmeticRewardIssue.InvalidConfiguration; return; }
        if (!firstClear && entry.policy == CosmeticRewardPolicy.FirstClear) { result.issue = CosmeticRewardIssue.NotFirstClear; return; }
        if (entry.chance <= 0 || entry.chance < 1 && Roll() >= entry.chance) { result.issue = CosmeticRewardIssue.ChanceMiss; return; }
        if (entry.mode == CosmeticRewardMode.Fixed)
        {
            if (!TryGet(entry.contentId, out var item)) { result.issue = CosmeticRewardIssue.InvalidConfiguration; return; }
            if (Owned(data, item)) { result.issue = CosmeticRewardIssue.AlreadyOwned; return; }
            Award(data, item, receipt); result.granted = 1; return;
        }
        for (int n = 0; n < entry.count; n++)
        {
            var pool = new List<CosmeticItem>();
            var available = new bool[4];
            foreach (var item in items)
                if ((entry.type == CosmeticType.Any || entry.type == item.Type) && entry.Allows(item.Rarity) && !Owned(data, item))
                { pool.Add(item); available[(int)item.Rarity] = true; }
            if (pool.Count == 0) { result.issue = CosmeticRewardIssue.EmptyPool; return; }
            double total = 0;
            for (int i = 0; i < 4; i++) if (available[i]) total += entry.rarityWeights.Get((ContentRarity)i);
            double roll = Roll() * total;
            ContentRarity rarity = ContentRarity.Common;
            for (int i = 0; i < 4; i++)
            {
                if (!available[i]) continue;
                rarity = (ContentRarity)i; roll -= entry.rarityWeights.Get(rarity);
                if (roll < 0) break;
            }
            pool.RemoveAll(item => item.Rarity != rarity);
            Award(data, pool[(int)(Roll() * pool.Count)], receipt); result.granted++;
        }
    }
    private double Roll()
    {
        double value = random();
        if (double.IsNaN(value) || value < 0 || value >= 1) throw new InvalidOperationException("Random source must return [0,1).");
        return value;
    }
    private static bool Owned(PlayerSaveData data, CosmeticItem item)
        => !item.RequiresUnlock || data.progression.content.unlockedCosmeticIds.Contains(item.ContentId);
    private static void Award(PlayerSaveData data, CosmeticItem item, CosmeticRewardReceipt receipt)
    {
        data.progression.content.unlockedCosmeticIds.Add(item.ContentId);
        receipt.awards.Add(new CosmeticAward { contentId = item.ContentId, displayName = item.DisplayName, type = item.Type, rarity = item.Rarity });
    }
}

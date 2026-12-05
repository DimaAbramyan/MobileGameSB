using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class PlayerResourceWallet
{
    [Zenject.InjectOptional] private Game.Infrastructure.Analytics.GameplayAnalytics analytics;
    private readonly SaveManager saveManager;
    private readonly ResourceCatalog resourceCatalog;
    private readonly Dictionary<ResourceKind, PlayerResource> resources = new();
    private bool loaded;
    internal SaveManager Persistence => saveManager;
    public SavePersistenceStatus PersistenceStatus => saveManager.PersistenceStatus;
    public event Action<SavePersistenceStatus> PersistenceStatusChanged
    { add => saveManager.PersistenceStatusChanged += value; remove => saveManager.PersistenceStatusChanged -= value; }

    public event Action<int, int> OnChanged;
    public event Action<int, int, int> OnResourcesChanged;
    public event Action<PlayerResource> OnResourceChanged;
    public event Action<PlayerResource, int> OnResourceAdded;

    public PlayerResourceWallet(ResourceCatalog resourceCatalog) : this(resourceCatalog, new SaveManager()) { }

    [Zenject.Inject]
    public PlayerResourceWallet(ResourceCatalog resourceCatalog, SaveManager saveManager)
    {
        this.resourceCatalog = resourceCatalog
            ?? throw new ArgumentNullException(nameof(resourceCatalog));
        this.saveManager = saveManager ?? throw new ArgumentNullException(nameof(saveManager));
    }

    public int Metal => Get(ResourceKind.Metal).Amount;
    public int Gold => Get(ResourceKind.Gold).Amount;
    public int Chip => Get(ResourceKind.Chip).Amount;

    // Legacy API and save terminology. Cores are now displayed as Chips.
    public int Cores => Chip;

    public PlayerResource Get(ResourceKind kind)
    {
        EnsureLoaded();
        return GetResourceInternal(kind);
    }

    public void Add(ResourceDefinition resource, int amount)
    {
        if (resource == null)
            throw new ArgumentNullException(nameof(resource));

        Add(resource.Kind, amount);
    }

    public void Add(ResourceKind kind, int amount)
    {
        EnsureLoaded();
        if (PersistenceStatus == SavePersistenceStatus.ReadOnly) return;

        int addedAmount = Mathf.Max(0, amount);
        if (addedAmount <= 0)
            return;

        PlayerResource resource = GetResourceInternal(kind);
        resource.Add(addedAmount);
        Save();
        NotifyChanged();
        if (kind == ResourceKind.Metal) analytics?.MetalCollected(addedAmount);
        OnResourceAdded?.Invoke(resource, addedAmount);
    }

    public void Add(int metalAmount, int coreAmount)
    {
        EnsureLoaded();
        if (PersistenceStatus == SavePersistenceStatus.ReadOnly) return;

        int addedMetal = Mathf.Max(0, metalAmount);
        int addedChip = Mathf.Max(0, coreAmount);
        if (addedMetal <= 0 && addedChip <= 0)
            return;

        PlayerResource metal = GetResourceInternal(ResourceKind.Metal);
        PlayerResource chip = GetResourceInternal(ResourceKind.Chip);
        metal.Add(addedMetal);
        chip.Add(addedChip);
        Save();
        NotifyChanged();

        if (addedMetal > 0) analytics?.MetalCollected(addedMetal);
        if (addedMetal > 0)
            OnResourceAdded?.Invoke(metal, addedMetal);
        if (addedChip > 0)
            OnResourceAdded?.Invoke(chip, addedChip);
    }

    public void AddGold(int amount)
    {
        Add(ResourceKind.Gold, amount);
    }

    // True means applied in memory; PersistenceStatus distinguishes pending disk writes.
    public bool TrySpend(ResourceKind kind, int amount, out SavePersistenceStatus persistence)
    { bool accepted = TrySpend(kind, amount); persistence = PersistenceStatus; return accepted; }
    public bool TrySpend(int metalCost, int coreCost, out SavePersistenceStatus persistence)
    { bool accepted = TrySpend(metalCost, coreCost); persistence = PersistenceStatus; return accepted; }
    public bool TrySpend(ResourceKind kind, int amount)
    {
        EnsureLoaded();
        if (PersistenceStatus == SavePersistenceStatus.ReadOnly) return false;

        PlayerResource resource = GetResourceInternal(kind);
        if (!resource.TrySpend(amount))
            return false;

        Save(true);
        NotifyChanged();
        return true;
    }

    public bool TrySpend(int metalCost, int coreCost) => TrySpend(metalCost, coreCost, true);

    internal bool TrySpend(int metalCost, int coreCost, bool saveImmediately)
    {
        EnsureLoaded();
        if (PersistenceStatus == SavePersistenceStatus.ReadOnly) return false;

        int metalAmount = Mathf.Max(0, metalCost);
        int chipAmount = Mathf.Max(0, coreCost);
        PlayerResource metal = GetResourceInternal(ResourceKind.Metal);
        PlayerResource chip = GetResourceInternal(ResourceKind.Chip);
        if (metal.Amount < metalAmount || chip.Amount < chipAmount)
            return false;

        metal.TrySpend(metalAmount);
        chip.TrySpend(chipAmount);
        Save(saveImmediately);
        NotifyChanged();
        return true;
    }

    public void Reset()
    {
        EnsureLoaded();
        if (PersistenceStatus == SavePersistenceStatus.ReadOnly) return;
        EnsureResourceModels();
        foreach (PlayerResource resource in resources.Values)
            resource.SetAmount(0);

        loaded = true;

        Save(true);

        NotifyChanged();
    }

    private PlayerResource GetResourceInternal(ResourceKind kind)
    {
        if (resources.TryGetValue(kind, out PlayerResource resource))
            return resource;

        resource = new PlayerResource(resourceCatalog.Get(kind));
        resources.Add(kind, resource);
        return resource;
    }

    private void EnsureResourceModels()
    {
        GetResourceInternal(ResourceKind.Metal);
        GetResourceInternal(ResourceKind.Gold);
        GetResourceInternal(ResourceKind.Chip);
    }

    private void EnsureLoaded()
    {
        if (loaded)
            return;
        loaded = true;
        EnsureResourceModels();
        ResourceSaveData data = saveManager.ReadProgression().resources;
        GetResourceInternal(ResourceKind.Metal).SetAmount(data.metal);
        GetResourceInternal(ResourceKind.Gold).SetAmount(data.gold);
        GetResourceInternal(ResourceKind.Chip).SetAmount(data.cores);
    }

    private SavePersistenceStatus Save(bool immediately = false)
    {
        var data = new ResourceSaveData
        {
            metal = GetResourceInternal(ResourceKind.Metal).Amount,
            gold = GetResourceInternal(ResourceKind.Gold).Amount,
            cores = GetResourceInternal(ResourceKind.Chip).Amount
        };
        bool saved = saveManager.UpdateProfile(profile =>
        {
            if (saveManager.TrackWaveLoot && profile.runState.hasActiveRun)
            {
                var before = profile.progression.resources;
                var pending = profile.runState.pendingWaveLoot;
                pending.metal += Mathf.Max(0, data.metal - before.metal);
                pending.gold += Mathf.Max(0, data.gold - before.gold);
                pending.cores += Mathf.Max(0, data.cores - before.cores);
            }
            profile.progression.resources = data;
        }, immediately);
        return saved && !saveManager.IsDirty ? SavePersistenceStatus.Saved : saveManager.PersistenceStatus;
    }

    internal void RefreshFromPersistence(bool notifyAdded = false)
    {
        int oldGold = Gold, oldChip = Chip;
        loaded = false;
        EnsureLoaded();
        NotifyChanged();
        if (notifyAdded && Gold > oldGold) OnResourceAdded?.Invoke(GetResourceInternal(ResourceKind.Gold), Gold - oldGold);
        if (notifyAdded && Chip > oldChip) OnResourceAdded?.Invoke(GetResourceInternal(ResourceKind.Chip), Chip - oldChip);
    }

    internal static bool TryApplyDelta(ResourceSaveData balance, int metal, int gold, int chips, out string reason)
    {
        long nextMetal = (long)balance.metal + metal, nextGold = (long)balance.gold + gold,
            nextChips = (long)balance.cores + chips;
        reason = "Insufficient resources or wallet limit reached.";
        if (nextMetal is < 0 or > int.MaxValue || nextGold is < 0 or > int.MaxValue
            || nextChips is < 0 or > int.MaxValue) return false;
        balance.metal = (int)nextMetal;
        balance.gold = (int)nextGold;
        balance.cores = (int)nextChips;
        reason = null;
        return true;
    }

    private void NotifyChanged()
    {
        PlayerResource metal = GetResourceInternal(ResourceKind.Metal);
        PlayerResource gold = GetResourceInternal(ResourceKind.Gold);
        PlayerResource chip = GetResourceInternal(ResourceKind.Chip);

        OnChanged?.Invoke(metal.Amount, chip.Amount);
        OnResourcesChanged?.Invoke(metal.Amount, gold.Amount, chip.Amount);
        OnResourceChanged?.Invoke(metal);
        OnResourceChanged?.Invoke(gold);
        OnResourceChanged?.Invoke(chip);
    }

}

using System;

// Uses the wallet's existing SaveManager transaction; no second balance or save file.
public sealed class InfiniteEntryService
{
    private readonly SaveManager saves;
    private readonly PlayerResourceWallet wallet;
    public bool HasPendingEntry => saves.ReadSnapshot().infiniteEntry?.pending == true;
    public InfiniteEntryService(SaveManager saves, PlayerResourceWallet wallet)
    {
        this.saves = saves; this.wallet = wallet;
        // A previous process never committed a first checkpoint: restore its debit once.
        if (HasPendingEntry) RefundPending();
    }
    internal bool CanReserve(InfiniteDifficultyProfile profile, out string errorKey)
    {
        errorKey = "infinite.error.save";
        if (profile == null || profile.entryMetalCost < 0
            || saves.PersistenceStatus != SavePersistenceStatus.Saved || HasPendingEntry) return false;
        if (saves.ReadRunState().hasActiveRun) { errorKey = "runRecovery.resolveFirst"; return false; }
        int cost = profile.entryMetalCost;
        if (wallet.Metal < cost) { errorKey = "infinite.error.metal"; return false; }
        errorKey = null;
        return true;
    }

    public bool TryReserve(InfiniteRunState run, InfiniteDifficultyProfile profile, out string errorKey)
    {
        errorKey = "infinite.error.save";
        if (run == null || !CanReserve(profile, out errorKey)) return false;
        errorKey = "infinite.error.save";
        int cost = profile.entryMetalCost;
        string id = Guid.NewGuid().ToString("N");
        run.entryId = id;
        bool saved = saves.UpdateProfile(data =>
        {
            if (data.progression.resources.metal < cost) throw new InvalidOperationException("Metal changed during Infinite reservation.");
            data.progression.resources.metal -= cost;
            data.infiniteEntry = new InfiniteEntryReceipt { pending = true, entryId = id, metalCost = cost };
        });
        wallet.RefreshFromPersistence();
        if (saved && saves.PersistenceStatus == SavePersistenceStatus.Saved) { errorKey = null; return true; }
        RefundPending(); // In-memory rollback also prevents SaveLifecycleHost retrying the debit alone.
        return false;
    }
    public bool RefundPending()
    {
        var receipt = saves.ReadSnapshot().infiniteEntry;
        if (receipt?.pending != true) return saves.PersistenceStatus == SavePersistenceStatus.Saved;
        if (saves.PersistenceStatus == SavePersistenceStatus.ReadOnly) return false;
        bool saved = saves.UpdateProfile(data =>
        {
            var pending = data.infiniteEntry;
            if (pending?.pending != true || pending.entryId != receipt.entryId) return;
            data.progression.resources.metal = checked(data.progression.resources.metal + pending.metalCost);
            data.infiniteEntry = null;
        });
        wallet.RefreshFromPersistence();
        return saved && saves.PersistenceStatus == SavePersistenceStatus.Saved;
    }
}

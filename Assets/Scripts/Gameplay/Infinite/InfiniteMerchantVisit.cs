using System;
using System.Collections.Generic;

[Serializable]
public sealed class InfiniteMerchantVisit
{
    public int nodeId, revision, refreshes;
    public int repairsLeft, barriersLeft, upgradesLeft, reforgesLeft, refreshesLeft;
    public string selectedReforge;
    public List<InfiniteMerchantOffer> offers = new();
    public List<InfiniteMerchantReforge> reforges = new();

    internal bool IsValid(InfiniteRunState run)
    {
        if (run.phase != InfiniteRunPhase.BetweenLevels || run.activeEvent != null
            || run.sector?.CurrentMerchant?.id != nodeId || revision < 0 || refreshes < 0
            || repairsLeft < 0 || barriersLeft < 0 || upgradesLeft < 0 || reforgesLeft < 0 || refreshesLeft < 0
            || offers == null || offers.Count > 64 || reforges == null || reforges.Count > 256) return false;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var offer in offers)
            if (offer == null || string.IsNullOrEmpty(offer.buffId) || !ids.Add(offer.buffId) || offer.price < 0) return false;
        ids.Clear();
        foreach (var reforge in reforges)
        {
            if (reforge == null || string.IsNullOrEmpty(reforge.source) || !ids.Add(reforge.source)
                || reforge.price < 0 || reforge.options == null || reforge.options.Count is < 1 or > 64) return false;
            var options = new HashSet<string>(StringComparer.Ordinal) { reforge.source };
            foreach (string option in reforge.options)
                if (string.IsNullOrEmpty(option) || !options.Add(option)) return false;
        }
        return string.IsNullOrEmpty(selectedReforge) || ids.Contains(selectedReforge);
    }
}

[Serializable]
public sealed class InfiniteMerchantOffer
{
    public string buffId;
    public int price;
    public bool bought;
}

[Serializable]
public sealed class InfiniteMerchantReforge
{
    public string source;
    public int price;
    public List<string> options = new();
}

internal enum InfiniteMerchantAction { Open, Buy, Repair, Barrier, Upgrade, BrowseReforge, StartReforge, CancelReforge, Reforge, Refresh, Leave }

internal readonly struct InfiniteMerchantCommand
{
    public readonly InfiniteMerchantAction Action;
    public readonly string Id;
    public readonly int Slot;
    public InfiniteMerchantCommand(InfiniteMerchantAction action, string id = null, int slot = -1)
    { Action = action; Id = id; Slot = slot; }
}

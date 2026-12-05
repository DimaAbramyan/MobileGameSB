using System;

[Serializable]
public sealed class InfiniteShipSelectionIntent
{
    public bool merchant;
    public int nodeId, revision, action;
    public string itemId;

    internal bool IsCurrent(InfiniteRunState run)
    {
        if (run.phase != InfiniteRunPhase.BetweenLevels || action < 0 || revision < 0) return false;
        if (merchant)
            return run.activeMerchant?.nodeId == nodeId && run.activeMerchant.revision == revision
                && (InfiniteMerchantAction)action is InfiniteMerchantAction.Buy or InfiniteMerchantAction.Upgrade
                    or InfiniteMerchantAction.Reforge or InfiniteMerchantAction.Repair or InfiniteMerchantAction.Barrier;
        return run.activeEvent?.nodeId == nodeId && run.activeEvent.Revision == revision;
    }

    internal bool Matches(InfiniteShipSelectionIntent other) => other != null && merchant == other.merchant
        && nodeId == other.nodeId && revision == other.revision && action == other.action && MatchesItem(other.itemId);

    internal bool MatchesItem(string id) => (itemId ?? string.Empty) == (id ?? string.Empty);

    internal static int FindSlot(WaveCheckpointData checkpoint, string id)
    {
        if (string.IsNullOrEmpty(id) || checkpoint.loadouts == null) return -1;
        int match = -1;
        for (int i = 0; i < checkpoint.loadouts.Length; i++)
        {
            if (checkpoint.loadouts[i]?.runShipId != id) continue;
            if (match >= 0) return -1;
            match = i;
        }
        return match;
    }
}

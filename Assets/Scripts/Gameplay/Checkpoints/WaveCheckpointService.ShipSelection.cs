using System.Collections.Generic;
using UnityEngine;

public sealed partial class WaveCheckpointService
{
    internal IReadOnlyList<ShipSelectionCandidate> GetShipSelectionTeam(PlayerController player)
        => player.GetShipSelectionTeam(content, Loadouts);

    internal bool TrySaveShipSelection(string runId, InfiniteRunState live, InfiniteShipSelectionIntent intent, bool cancel)
    {
        if (intent == null || live == null || !intent.IsCurrent(live) || PersistenceStatus != SavePersistenceStatus.Saved)
            return false;
        string expected = saves.ReadRunState().payloadJson;
        var checkpoint = Read();
        var run = checkpoint?.infinite;
        if (checkpoint?.runId != runId || run?.sector?.sectorIndex != live.sector?.sectorIndex
            || run?.currentLevelIndex != live.currentLevelIndex || !intent.IsCurrent(run)) return false;
        if (cancel ? !intent.Matches(run.shipSelection) : run.shipSelection != null) return false;
        if (!cancel)
        {
            var liveLoadouts = Loadouts;
            if (liveLoadouts == null || liveLoadouts.Length != checkpoint.loadouts.Length) return false;
            var ids = new HashSet<string>();
            for (int i = 0; i < liveLoadouts.Length; i++)
            {
                string id = liveLoadouts[i]?.runShipId;
                if (string.IsNullOrEmpty(id) || !ids.Add(id)) return false;
                checkpoint.loadouts[i].runShipId = id;
            }
        }
        run.shipSelection = cancel ? null : intent;
        if (!IsValid(checkpoint)) return false;
        var payload = JsonUtility.ToJson(checkpoint);
        bool accepted = false;
        bool saved = saves.UpdateProfile(profile =>
        {
            if (!profile.runState.hasActiveRun || profile.runState.modeId != Mode || profile.runState.payloadJson != expected) return;
            profile.runState.payloadJson = payload;
            accepted = true;
        });
        if (!accepted || !saved && PersistenceStatus != SavePersistenceStatus.PendingRetry) return false;
        live.shipSelection = run.shipSelection;
        Changed?.Invoke();
        return true;
    }
}

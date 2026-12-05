using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class WaveCheckpointService
{
    internal int MerchantMetal => wallet.Metal;

    internal bool TryGetMerchantHull(SaveData loadout, out HullContentDefinition hull)
    {
        hull = null;
        if (loadout == null || content == null) return false;
        return content.TryGetHull(loadout.hullContentId, out hull) || content.TryGetHullByShipId(loadout.shipId, out hull);
    }

    internal bool TryCommitMerchantAction(string runId, InfiniteRunState live, int nodeId, InfiniteMerchantCommand command,
        PlayerRunState vitals, InfiniteMerchantShop shop, out WaveCheckpointData committed)
        => TryCommitSelectedMerchantAction(runId, live, nodeId, command, vitals, shop, null, out committed);

    internal bool TryCommitSelectedMerchantAction(string runId, InfiniteRunState live, int nodeId, InfiniteMerchantCommand command,
        PlayerRunState vitals, InfiniteMerchantShop shop, string shipId, out WaveCheckpointData committed)
    {
        committed = null;
        if (live?.sector == null || live.activeEvent != null || live.phase != InfiniteRunPhase.BetweenLevels
            || PersistenceStatus != SavePersistenceStatus.Saved || vitals == null) return false;

        string expected = saves.ReadRunState().payloadJson;
        var draft = Read();
        var run = draft?.infinite;
        var graph = run?.sector;
        if (draft?.mode != BattleMode.Infinite || draft.runId != runId || run?.HasLevelReward != true
            || graph == null || graph.sectorIndex != live.sector.sectorIndex || run.currentLevelIndex != live.currentLevelIndex
            || graph.routePosition != live.sector.routePosition || graph.pendingArrival != live.sector.pendingArrival
            || graph.portalSelecting != live.sector.portalSelecting || graph.portalTarget != live.sector.portalTarget
            || run.activeMerchant?.revision != live.activeMerchant?.revision
            || run.activeMerchant?.nodeId != live.activeMerchant?.nodeId) return false;

        bool opening = command.Action == InfiniteMerchantAction.Open;
        if (run.shipSelection is { } intent)
        {
            int slot = InfiniteShipSelectionIntent.FindSlot(draft, shipId);
            if (!intent.merchant || !intent.IsCurrent(run) || !intent.Matches(live.shipSelection)
                || command.Action != (InfiniteMerchantAction)intent.action || !intent.MatchesItem(command.Id) || slot < 0) return false;
            command = new InfiniteMerchantCommand(command.Action, command.Id, slot);
            run.shipSelection = null;
        }
        else if (shipId != null) return false;
        draft.player = vitals;
        if (opening)
        {
            if (run.activeMerchant != null) return false;
            if (graph.CurrentMerchant?.id != nodeId)
            {
                if (!graph.TryGetAvailable(nodeId, out var node) || node.type != InfiniteMapNodeType.Merchant) return false;
                graph.BeginVisit(node);
            }
            shop.Open(draft, nodeId);
        }
        else if (run.activeMerchant?.nodeId != nodeId) return false;
        run.pendingSectorModifiers = new List<InfiniteSectorModifier>(live.pendingSectorModifiers ?? new());

        bool accepted = false;
        bool persisted = saves.UpdateProfile(profile =>
        {
            if (!profile.runState.hasActiveRun || profile.runState.modeId != Mode || profile.runState.payloadJson != expected) return;
            var balance = new ResourceSaveData { metal = profile.progression.resources.metal };
            if (!opening && !shop.Apply(draft, balance, command) || !IsValid(draft)) return;
            string payload = JsonUtility.ToJson(draft);
            profile.progression.resources.metal = balance.metal;
            profile.runState.payloadJson = payload;
            accepted = true;
        });
        if (!accepted || !persisted && PersistenceStatus != SavePersistenceStatus.PendingRetry) return false;
        committed = draft;
        wallet.RefreshFromPersistence();
        Changed?.Invoke();
        return true;
    }
}

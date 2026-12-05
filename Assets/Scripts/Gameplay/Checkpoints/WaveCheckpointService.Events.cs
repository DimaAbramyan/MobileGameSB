using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class WaveCheckpointService
{
    internal bool TryCommitEvent(string runId, InfiniteRunState live, int nodeId, int revision, int choiceIndex,
        PlayerRunState livePlayer, Func<RunBuffDefinition, RunBuffState, bool> canOffer, out WaveCheckpointData committed, out string reason)
        => TryCommitSelectedEvent(runId, live, nodeId, revision, choiceIndex, livePlayer, canOffer, null, out committed, out reason);

    internal bool TryCommitSelectedEvent(string runId, InfiniteRunState live, int nodeId, int revision, int choiceIndex,
        PlayerRunState livePlayer, Func<RunBuffDefinition, RunBuffState, bool> canOffer, string shipId,
        out WaveCheckpointData committed, out string reason)
    {
        committed = null;
        reason = "The event checkpoint is unavailable.";
        var catalog = infinite?.Configuration.eventCatalog;
        if ((revision < 0) != (choiceIndex < 0) || live?.sector == null || live.phase != InfiniteRunPhase.BetweenLevels
            || catalog == null || PersistenceStatus != SavePersistenceStatus.Saved) return false;

        var checkpoint = Read();
        if (checkpoint?.mode != BattleMode.Infinite || checkpoint.runId != runId || !checkpoint.infinite.HasLevelReward
            || !catalog.Validate(out reason)
            || checkpoint.infinite.currentLevelIndex != live.currentLevelIndex) return false;

        reason = "The event checkpoint is unavailable.";
        checkpoint.infinite.EnsureEventUsage();
        var saved = checkpoint.infinite.activeEvent;
        if (revision < 0 ? saved != null || live.activeEvent != null
            : saved == null || saved.nodeId != nodeId || saved.Revision != revision
                || live.activeEvent?.Revision != revision || live.activeEvent.nodeId != nodeId
                || checkpoint.infinite.sector.sectorIndex != live.sector.sectorIndex)
            return false;
        int selectedSlot = InfiniteShipSelectionIntent.FindSlot(checkpoint, shipId);
        if (checkpoint.infinite.shipSelection is { } intent)
        {
            if (intent.merchant || !intent.IsCurrent(checkpoint.infinite) || intent.action != choiceIndex || selectedSlot < 0
                || !intent.Matches(live.shipSelection)) return false;
            checkpoint.infinite.shipSelection = null;
        }
        else if (shipId != null) return false;

        if (revision < 0)
        {
            var graph = checkpoint.infinite.sector;
            if (graph == null) return false;
            if (graph.sectorIndex != live.sector.sectorIndex)
            {
                // A newly generated sector may first be persisted when its next activity is opened.
                if (graph.nodes[^1].state != InfiniteMapNodeState.Completed
                    || live.sector.sectorIndex - graph.sectorIndex != 1) return false;
                graph = checkpoint.infinite.sector = live.Copy().sector;
            }
            if (!graph.TryGetAvailable(nodeId, out var node) || node.type != InfiniteMapNodeType.Event) return false;
            if (!OpenEvent(checkpoint.infinite, catalog, node))
            {
                // Older maps can contain duplicate assignments. Complete an exhausted visit
                // atomically without opening or rewarding it.
                graph.BeginVisit(node);
                graph.CompleteVisit();
                (graph.eventDiagnostics ??= new()).Add($"Node {node.id}: exhausted legacy event skipped.");
            }
        }

        if (live.pendingSectorModifiers != null)
            checkpoint.infinite.pendingSectorModifiers = new List<InfiniteSectorModifier>(live.pendingSectorModifiers);
        string expectedPayload = saves.ReadRunState().payloadJson;
        bool accepted = false;
        string error = null;
        bool persisted = saves.UpdateProfile(profile =>
        {
            if (!profile.runState.hasActiveRun || profile.runState.modeId != Mode
                || profile.runState.payloadJson != expectedPayload) return;
            if (revision >= 0 && livePlayer != null) checkpoint.player = livePlayer;
            // The choice, resource balances, blueprints and checkpoint share a single commit.
            // Effects work on this draft, so a rejected effect discards the entire choice.
            var progression = JsonUtility.FromJson<ProgressionSaveData>(JsonUtility.ToJson(profile.progression));
            if (revision >= 0 && !TryApplyEventChoice(checkpoint, progression, catalog, choiceIndex, canOffer, out error, infinite.Configuration.runBuffCatalog, selectedSlot))
                return;
            if (!IsValid(checkpoint))
            { error = "This choice would produce an invalid checkpoint."; return; }
            profile.progression = progression;
            profile.runState.payloadJson = JsonUtility.ToJson(checkpoint);
            accepted = true;
        });
        if (!accepted || !persisted && PersistenceStatus != SavePersistenceStatus.PendingRetry)
        {
            if (error != null) reason = error;
            return false;
        }

        committed = checkpoint;
        reason = null;
        if (choiceIndex >= 0) wallet.RefreshFromPersistence(notifyAdded: true);
        Changed?.Invoke();
        return true;
    }

    private static bool OpenEvent(InfiniteRunState run, InfiniteEventCatalog catalog, InfiniteMapNode node)
    {
        run.EnsureEventUsage();
        var definition = catalog.Find(node.eventData.eventId);
        if (definition == null)
        {
            // Legacy generated nodes contain placeholder IDs.
            var assignment = catalog.PickAvailable(run.sector.seed, node.id, run.sector.generationParameters, run.eventUsage, null);
            if (assignment == null) return false;
            node.eventData = assignment;
            definition = catalog.Find(node.eventData.eventId);
        }
        if (InfiniteEventCatalog.Remaining(definition, run.eventUsage) == 0) return false;
        run.RecordEvent(definition.id);
        run.activeEvent = new InfiniteEventState { nodeId = node.id };
        run.activeEvent.Enter(definition.initialStageId);
        run.sector.BeginVisit(node);
        return true;
    }

    internal bool TryOpenEventPreview(InfiniteRunState live, int nodeId, PlayerRunState player,
        out WaveCheckpointData draft, out ProgressionSaveData progression)
    {
        draft = null;
        progression = null;
        var catalog = infinite.Configuration.eventCatalog;
        if (catalog == null || !catalog.Validate(out _) || live?.phase != InfiniteRunPhase.BetweenLevels
            || live.activeEvent != null || live.sector == null || (uint)nodeId >= (uint)live.sector.nodes.Length
            || live.sector.nodes[nodeId].type != InfiniteMapNodeType.Event) return false;

        draft = new WaveCheckpointData { infinite = live.Copy(), player = player };
        if (!OpenEvent(draft.infinite, catalog, draft.infinite.sector.nodes[nodeId])) return false;
        progression = saves.ReadProgression();
        return true;
    }

    internal bool TryAdvanceEventPreview(ref WaveCheckpointData draft, ref ProgressionSaveData profile, int index,
        Func<RunBuffDefinition, RunBuffState, bool> canOffer, out string reason)
        => TryAdvanceSelectedEventPreview(ref draft, ref profile, index, canOffer, out reason, -1);

    internal bool TryAdvanceSelectedEventPreview(ref WaveCheckpointData draft, ref ProgressionSaveData profile, int index,
        Func<RunBuffDefinition, RunBuffState, bool> canOffer, out string reason, int selectedSlot)
    {
        var choiceDraft = JsonUtility.FromJson<WaveCheckpointData>(JsonUtility.ToJson(draft));
        var progression = JsonUtility.FromJson<ProgressionSaveData>(JsonUtility.ToJson(profile));
        if (!TryApplyEventChoice(choiceDraft, progression, infinite.Configuration.eventCatalog, index, canOffer,
            out reason, infinite.Configuration.runBuffCatalog, selectedSlot)) return false;
        draft = choiceDraft;
        profile = progression;
        return true;
    }

    private static bool TryApplyEventChoice(WaveCheckpointData checkpoint, ProgressionSaveData progression,
        InfiniteEventCatalog catalog, int index, Func<RunBuffDefinition, RunBuffState, bool> canOffer,
        out string reason, RunBuffCatalog buffs, int selectedSlot = -1)
    {
        var run = checkpoint.infinite;
        var state = run.activeEvent;
        var node = run.sector.nodes[state.nodeId];
        var stage = catalog.Find(node.eventData.eventId)?.FindStage(state.stageId);
        reason = "This choice is unavailable.";
        if (stage == null || (uint)index >= (uint)stage.choices.Length) return false;
        var choice = stage.choices[index];
        var context = new InfiniteEventContext(progression, checkpoint, buffs, node.eventData.seed, canOffer, selectedSlot);
        foreach (var effect in choice.consequences)
            if (!effect.TryApply(context, out reason)) return false;
        state.visits[^1].choiceIndex = index;
        if (choice.CompletesEvent)
        {
            run.sector.CompleteVisit();
            run.activeEvent = null;
        }
        else state.Enter(choice.nextStageId);
        reason = null;
        return true;
    }
}

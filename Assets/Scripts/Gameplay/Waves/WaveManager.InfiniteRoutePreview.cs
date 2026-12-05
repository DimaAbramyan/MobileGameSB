using System.Collections;
using UnityEngine;

public partial class WaveManager
{
    private PlayerRunState routePreviewPlayer;
    private CollectiblePickup[] routePreviewHiddenPickups;
    private Vector4 routePreviewPoints;
    private Random.State routePreviewRandom;

    private bool TryStartRoutePreview(InfiniteMapNode node, out string reason)
    {
        var player = playerController.CaptureRunState();
        var random = Random.state;
        if (!infinite.TryPreviewRouteBattle(node, out reason)) return false;

        routePreviewPlayer = player;
        infiniteTransitionScheduled = false;
        routePreviewPoints = new Vector4(PointsCollector.Points, PointsCollector.MaxPoints,
            PointsCollector.Bonuses, PointsCollector.MaxBonuses);
        routePreviewRandom = random;
        routePreviewHiddenPickups = FindObjectsByType<CollectiblePickup>(FindObjectsSortMode.None);
        foreach (var pickup in routePreviewHiddenPickups)
            if (pickup.gameObject.scene == gameObject.scene) pickup.gameObject.SetActive(false);
        runBuffs?.BindTeam(playerController);
        return true;
    }

    private void ReturnFromRoutePreview()
    {
        if (routePreviewPlayer == null || infiniteTransitionScheduled) return;
        infiniteTransitionScheduled = true;
        infiniteWaveActive = false;
        if (waveRoutine != null) StopCoroutine(waveRoutine);
        waveRoutine = StartCoroutine(AdvanceInfiniteLevel());
    }

    private bool RestoreRoutePreview()
    {
        foreach (var pickup in FindObjectsByType<CollectiblePickup>(FindObjectsSortMode.None))
            if (pickup.gameObject.scene == gameObject.scene)
            {
                pickup.gameObject.SetActive(false);
                Destroy(pickup.gameObject);
            }
        foreach (var pickup in routePreviewHiddenPickups)
            if (pickup != null && pickup.gameObject.scene == gameObject.scene) pickup.gameObject.SetActive(true);
        routePreviewHiddenPickups = null;

        infinite.RestoreRouteAfterPreview();
        runBuffs?.BindTeam(playerController);
        bool restored = playerController.RestoreRunState(routePreviewPlayer);
        routePreviewPlayer = null;
        Random.state = routePreviewRandom;
        PointsCollector.Points = routePreviewPoints.x;
        PointsCollector.MaxPoints = routePreviewPoints.y;
        PointsCollector.Bonuses = routePreviewPoints.z;
        PointsCollector.MaxBonuses = routePreviewPoints.w;
        if (!restored) Debug.LogError("Could not restore the team after the route battle preview.", this);
        return restored;
    }

    private IEnumerator PreviewRouteEvent(InfiniteMapNode node)
    {
        var catalog = infinite.Configuration.eventCatalog;
        if (!checkpoints.TryOpenEventPreview(infinite.Current, node.id, playerController.CaptureRunState(),
            out var draft, out var progression))
        {
            infiniteRouteView.Refresh("Event preview is unavailable.", true);
            yield break;
        }

        var definition = catalog.Find(draft.infinite.sector.nodes[node.id].eventData.eventId);
        var view = infiniteRouteView.OpenEvent(catalog.eventPrefab);
        bool Offer(RunBuffDefinition buff, RunBuffState state) => runBuffs != null && runBuffs.CanOffer(buff, state);
        while (!IsBattleFinished && view != null && draft.infinite.activeEvent is { } state)
        {
            var stage = definition.FindStage(state.stageId);
            view.Show(stage, definition.title);
            while (!IsBattleFinished && view != null)
            {
                yield return null;
                if (IsBattleFinished || view == null) yield break;
                int choice = view.TakeSelection();
                if (choice < 0 || choice >= stage.choices.Length) continue;
                int slot = -1;
                var description = stage.choices[choice].GetShipTarget(infinite.Configuration.runBuffCatalog, out var eligible);
                if (description != null)
                {
                    yield return ShowShipSelection(description, eligible, selected => slot = selected.Candidate.Ship.RunSlot);
                    if (IsBattleFinished || view == null) yield break;
                    if (slot < 0) { view.Show(stage, definition.title); continue; }
                }
                if (checkpoints.TryAdvanceSelectedEventPreview(ref draft, ref progression, choice, Offer, out string reason, slot))
                    break;
                view.ShowUnavailable(reason);
            }
        }
        infiniteRouteView?.CloseEvent();
    }
}


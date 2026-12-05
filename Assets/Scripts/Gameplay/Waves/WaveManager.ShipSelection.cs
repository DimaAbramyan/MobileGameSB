using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Localization;

public partial class WaveManager
{
    private IEnumerator SelectInfiniteShip(InfiniteShipSelectionIntent intent, LocalizedString description,
        Func<ShipSelectionCandidate, bool> eligible, Action<string> selected)
    {
        var current = infinite.Current;
        if (description == null || infinite.Configuration.shipSelection == null) yield break;
        if (current.shipSelection == null)
        {
            if (!checkpoints.TrySaveShipSelection(runId, current, intent, cancel: false)) yield break;
            yield return WaitForInfiniteEventSave();
        }
        if (!intent.Matches(current.shipSelection) || infiniteRouteView == null || IsBattleFinished
            || checkpoints.PersistenceStatus != SavePersistenceStatus.Saved) yield break;

        yield return ShowShipSelection(description, eligible, result => selected(result.Candidate.Id));
    }

    private IEnumerator ShowShipSelection(LocalizedString description, Func<ShipSelectionCandidate, bool> eligible,
        Action<ShipSelectionResult> selected)
    {
        if (infiniteRouteView == null || infinite.Configuration.shipSelection == null) yield break;
        ShipSelectionResult? result = null;
        var window = ShipSelection.Show(infinite.Configuration.shipSelection, infiniteRouteView.Window.transform,
            checkpoints.GetShipSelectionTeam(playerController), ShipSelection.Text("title"), description, eligible, value => result = value);
        while (!result.HasValue && !IsBattleFinished && window != null) yield return null;
        if (window != null && !result.HasValue) Destroy(window.gameObject);
        if (result?.Outcome == ShipSelectionOutcome.Selected) selected(result.Value);
    }

    private IEnumerator CancelInfiniteShipSelection()
    {
        var current = infinite.Current;
        if (current.shipSelection is { } intent
            && checkpoints.TrySaveShipSelection(runId, current, intent, cancel: true))
            yield return WaitForInfiniteEventSave();
    }
}

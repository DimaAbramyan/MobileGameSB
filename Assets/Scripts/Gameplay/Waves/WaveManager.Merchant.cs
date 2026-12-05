using System.Collections;
using UnityEngine;

public partial class WaveManager
{
    private IEnumerator WaitForInfiniteMerchant(InfiniteMapNode node, bool preview = false)
    {
        var current = infinite.Current;
        var config = infinite.Configuration;
        var shop = new InfiniteMerchantShop(config, (definition, state) => runBuffs != null && runBuffs.CanOffer(definition, state));
        WaveCheckpointData data;
        if (preview)
        {
            data = new WaveCheckpointData { infinite = current.Copy(), player = playerController.CaptureRunState(), loadouts = checkpoints.Loadouts };
            shop.Open(data, node.id);
        }
        else if (current.activeMerchant != null)
            data = checkpoints.Read();
        else
        {
            if (!CommitMerchant(shop, node.id, new InfiniteMerchantCommand(InfiniteMerchantAction.Open), out data))
            {
                infiniteRouteView.Refresh(InfinitePreparationPanel.Text("infinite.error.save"), true);
                yield break;
            }
            yield return WaitForInfiniteEventSave();
            if (IsBattleFinished || infiniteRouteView == null || checkpoints.PersistenceStatus != SavePersistenceStatus.Saved) yield break;
        }
        if (data?.infinite.activeMerchant == null) yield break;

        var view = infiniteRouteView.OpenMerchant(config.merchant);
        Show(data);
        while (!IsBattleFinished && view != null)
        {
            yield return null;
            if (IsBattleFinished || view == null) yield break;
            var pending = current.shipSelection;
            var request = pending != null && pending.merchant
                ? new InfiniteMerchantCommand((InfiniteMerchantAction)pending.action, pending.itemId) : view.TakeCommand();
            if (request is not { } command) continue;
            if (preview) break;
            var description = shop.ShipTargetDescription(command);
            string shipId = null;
            if (description != null || pending != null)
            {
                var intent = pending ?? new InfiniteShipSelectionIntent { merchant = true, nodeId = node.id,
                    revision = current.activeMerchant.revision, action = (int)command.Action, itemId = command.Id };
                yield return SelectInfiniteShip(intent, description, member => shop.CanTarget(data, command, member.Ship), id => shipId = id);
                if (IsBattleFinished || view == null) yield break;
                if (shipId == null)
                {
                    yield return CancelInfiniteShipSelection();
                    if (current.shipSelection != null) yield break;
                    Show(data);
                    continue;
                }
            }
            if (!CommitMerchant(shop, node.id, command, out var saved, shipId))
            {
                yield return CancelInfiniteShipSelection();
                if (current.shipSelection != null) yield break;
                view.ShowError();
                continue;
            }
            yield return WaitForInfiniteEventSave();
            if (IsBattleFinished || view == null || checkpoints.PersistenceStatus != SavePersistenceStatus.Saved) yield break;
            if (command.Action == InfiniteMerchantAction.Leave) break;
            data = saved;
            Show(saved);
        }
        infiniteRouteView?.CloseMerchant();

        void Show(WaveCheckpointData saved) => view.Show(new InfiniteMerchantPresentation(config, shop, saved, checkpoints.MerchantMetal,
            loadout => checkpoints.TryGetMerchantHull(loadout, out var hull)
                ? (hull.DisplayName, hull.Icon) : (loadout?.shipName, null), preview));
    }

    private bool CommitMerchant(InfiniteMerchantShop shop, int nodeId, InfiniteMerchantCommand command, out WaveCheckpointData saved,
        string shipId = null)
    {
        var current = infinite.Current;
        if (!checkpoints.TryCommitSelectedMerchantAction(runId, current, nodeId, command, playerController.CaptureRunState(), shop, shipId, out saved))
            return false;
        var committed = saved.infinite;
        for (int i = 0; i < current.sector.nodes.Length; i++)
            current.sector.nodes[i].state = committed.sector.nodes[i].state;
        current.sector.ApplyNavigation(committed.sector);
        current.activeMerchant = committed.activeMerchant;
        current.shipSelection = committed.shipSelection;
        if (command.Action is InfiniteMerchantAction.Buy or InfiniteMerchantAction.Upgrade or InfiniteMerchantAction.Reforge)
            runBuffs.ApplyRewardState(committed.runBuffs);
        if (command.Action is InfiniteMerchantAction.Buy or InfiniteMerchantAction.Upgrade or InfiniteMerchantAction.Reforge
            or InfiniteMerchantAction.Repair or InfiniteMerchantAction.Barrier)
            playerController.ApplyMerchantVitals(saved.player);
        return true;
    }
}

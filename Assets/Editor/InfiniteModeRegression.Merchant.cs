using System;
using System.Linq;
using UnityEngine;

public static partial class InfiniteModeRegression
{
    public static void MerchantTransactions()
    {
        using var scene = new GrazingPreview();
        using var f = new Fixture(scene.Create);
        var map = f.Asset<InfiniteMapConfig>();
        map.routeCount = 1;
        map.combatLayerCount = 1;
        map.nodeTypes = new[] { new InfiniteMapNodeRule { type = InfiniteMapNodeType.Merchant } };
        f.config.sectorConfigurations = new[] { map };
        f.config.merchant.allowedOfferIds = new[] { "fire-rate", "kinetic-damage", "plasma-damage", "pickup-radius" };
        f.Start();
        f.run.Current.runBuffs.buffs.Add(new RunBuffProgress { id = "kinetic-damage", level = 5 });
        Check(f.checkpoint.Capture(f.Snapshot()), "Initial battle checkpoint failed");
        for (int i = 0; i < f.run.Current.level.waves.Count; i++)
            Check(f.run.TryCompleteWave(1, i), "Completing the initial battle failed");
        f.run.EnterBetweenLevels();
        Check(f.checkpoint.Capture(f.Snapshot()), "Could not save the route");
        Check(f.saves.UpdateProgression(p => p.resources.metal = 0, true), "Could not set wallet");

        var method = typeof(WaveCheckpointService).GetMethod("TryCommitMerchantAction", Fields);
        var parameters = method.GetParameters();
        var commandType = parameters[3].ParameterType;
        var actionType = commandType.GetField("Action").FieldType;
        var shopType = parameters[5].ParameterType;
        Func<RunBuffDefinition, RunBuffState, bool> canOffer = (definition, state) =>
            definition.SupportsMode(BattleMode.Infinite) && definition.CanOffer(null);
        var shop = shopType.GetConstructors(Fields).Single().Invoke(new object[] { f.config, canOffer });
        WaveCheckpointData data = f.checkpoint.Read();
        var checkpoints = f.checkpoint;
        var run = f.run;
        bool Commit(string action, string id = null, int slot = -1)
        {
            var command = Activator.CreateInstance(commandType, new[] { Enum.Parse(actionType, action), id, (object)slot });
            var vitals = JsonUtility.FromJson<PlayerRunState>(JsonUtility.ToJson(data.player));
            var args = new[] { (object)"isolated-run", run.Current, 1, command, vitals, shop, null };
            if (!(bool)method.Invoke(checkpoints, args)) return false;
            data = checkpoints.Read();
            return run.TryRestore(data.infinite, out _);
        }

        Check(Commit("Open") && data.infinite.activeMerchant.offers.Count == 4, "Stock was not saved on entry");
        string stock = JsonUtility.ToJson(data.infinite.activeMerchant);
        Check(!Commit("Open") && JsonUtility.ToJson(checkpoints.Read().infinite.activeMerchant) == stock, "Opening rerolled the stock");
        string offer = data.infinite.activeMerchant.offers.Find(entry => entry.buffId == "fire-rate").buffId;
        Check(!Commit("Buy", offer) && !data.infinite.activeMerchant.offers.Find(entry => entry.buffId == offer).bought,
            "An unaffordable purchase changed stock");
        Check(f.saves.UpdateProgression(p => p.resources.metal = 1000, true), "Could not fund the wallet");
        Check(Commit("Buy", offer) && !Commit("Buy", offer)
            && f.saves.ReadProgression().resources.metal == 965, "Purchase did not debit exactly once");
        Check(Commit("Repair", slot: 0) && data.player.ships[0].health == 7f && data.player.ships[0].shield == 2f, "Repair changed other vitals");
        f.team.AllSavesThatLoaded[0].runShipId = "merchant-repair-target";
        int repairAction = Convert.ToInt32(Enum.Parse(actionType, "Repair"));
        var targetIntent = new InfiniteShipSelectionIntent { merchant = true, nodeId = 1,
            revision = data.infinite.activeMerchant.revision, action = repairAction };
        var queueTarget = typeof(WaveCheckpointService).GetMethod("TrySaveShipSelection", Fields);
        int beforeRepair = f.saves.ReadProgression().resources.metal;
        Check((bool)queueTarget.Invoke(checkpoints, new object[] { "isolated-run", run.Current, targetIntent, false })
            && f.saves.ReadProgression().resources.metal == beforeRepair
            && !Commit("Repair", slot: 0), "Pending selection allowed repair before confirmation");
        var selectedRepair = typeof(WaveCheckpointService).GetMethod("TryCommitSelectedMerchantAction", Fields);
        var repairCommand = Activator.CreateInstance(commandType, new[] { Enum.Parse(actionType, "Repair"), null, (object)-1 });
        var repairArgs = new object[] { "isolated-run", run.Current, 1, repairCommand, data.player, shop, "merchant-repair-target", null };
        Check((bool)selectedRepair.Invoke(checkpoints, repairArgs) && !(bool)selectedRepair.Invoke(checkpoints, repairArgs),
            "Selected merchant repair failed or replayed");
        data = checkpoints.Read();
        Check(run.TryRestore(data.infinite, out _) && data.player.ships[0].health == 8f
            && f.saves.ReadProgression().resources.metal == beforeRepair - f.config.merchant.repair.price,
            "Selected repair did not settle with its cost");
        Check(Commit("Barrier", slot: 0) && Commit("Barrier", slot: 0) && !Commit("Barrier", slot: 0)
            && data.player.ships[0].permanentBarrier == 2f && data.player.ships[0].temporaryBarrier == 0f, "Barrier limit or type was incorrect");
        Check(Commit("Upgrade", "kinetic-damage") && !Commit("Upgrade", "kinetic-damage"), "Upgrade limit was not enforced");
        Check(Commit("Refresh") && !Commit("Refresh") && data.infinite.activeMerchant.barriersLeft == 0
            && data.infinite.activeMerchant.upgradesLeft == 0, "Refresh reset a service limit");
        Check(Commit("StartReforge", "kinetic-damage"), "Reforge options were unavailable");
        string[] options = data.infinite.activeMerchant.reforges.Single().options.ToArray();
        Check(!options.Contains("kinetic-damage") && options.All(id => f.config.runBuffCatalog.TryGet(id, out var item)
            && item.Rarity == ContentRarity.Common), "Reforge changed rarity or offered its source");
        int before = f.saves.ReadProgression().resources.metal;
        Check(Commit("CancelReforge") && Commit("StartReforge", "kinetic-damage")
            && options.SequenceEqual(data.infinite.activeMerchant.reforges.Single().options)
            && before == f.saves.ReadProgression().resources.metal, "Cancel rerolled or charged for a preview");

        var recoveredSaves = new SaveManager(f.root);
        run = new InfiniteRunService(f.config, f.generator, new TemplateInfiniteWaveSource(f.config));
        using var recovery = f.CreateCheckpoint(recoveredSaves, new PlayerResourceWallet(f.resources, recoveredSaves), run, new TeamSave());
        checkpoints = recovery;
        Check(recovery.TryPrepareContinue(), "Could not restore a saved reforge choice");
        data = recovery.Read();
        Check(data.infinite.activeMerchant.selectedReforge == "kinetic-damage" && options.SequenceEqual(data.infinite.activeMerchant.reforges.Single().options),
            "The pending reforge was lost");
        Check(Commit("Reforge", options[0]) && !Commit("Reforge", options[0])
            && data.infinite.runBuffs.buffs.Find(item => item.id == "kinetic-damage").level == 5
            && recoveredSaves.ReadProgression().resources.metal == before - 25, "Reforge did not settle exactly one rank and debit");
        Check(Commit("Leave") && data.infinite.activeMerchant == null && !Commit("Open")
            && data.infinite.sector.nodes[2].state == InfiniteMapNodeState.Available && data.infinite.currentLevelIndex == 1,
            "A finished merchant replayed or blocked the route");
    }
}

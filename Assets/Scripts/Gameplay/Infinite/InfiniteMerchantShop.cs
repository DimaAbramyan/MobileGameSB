using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Localization;

internal sealed class InfiniteMerchantShop
{
    private readonly InfiniteMerchantSettings settings;
    private readonly RunBuffCatalog catalog;
    private readonly Func<RunBuffDefinition, RunBuffState, bool> canOffer;

    internal InfiniteMerchantShop(InfiniteModeConfig config, Func<RunBuffDefinition, RunBuffState, bool> canOffer)
    { settings = config.merchant; catalog = config.runBuffCatalog; this.canOffer = canOffer; }

    internal InfiniteMerchantVisit Open(WaveCheckpointData draft, int nodeId)
    {
        var visit = new InfiniteMerchantVisit
        {
            nodeId = nodeId,
            repairsLeft = settings.repair.Available,
            barriersLeft = settings.barrier.Available,
            upgradesLeft = settings.upgrade.Available,
            reforgesLeft = settings.reforge.Available,
            refreshesLeft = settings.refresh.Available
        };
        draft.infinite.activeMerchant = visit;
        visit.offers = MakeStock(draft, visit);
        return visit;
    }

    private static InfiniteRandomStream Stream(InfiniteRunState run, int node, int number, ulong purpose)
        => new(unchecked((uint)run.sector.seed ^ (ulong)(uint)node * 0xD6E8FEB86659FD93UL
            ^ (ulong)(uint)number * 0x9E3779B97F4A7C15UL ^ purpose));

    private List<InfiniteMerchantOffer> MakeStock(WaveCheckpointData draft, InfiniteMerchantVisit visit)
    {
        var random = Stream(draft.infinite, visit.nodeId, visit.refreshes, 0x4D4552434853544FUL);
        var pools = new List<(InfiniteMerchantRarity tier, List<RunBuffDefinition> buffs)>();
        foreach (var tier in settings.rarities)
        {
            if (tier.weight <= 0) continue;
            var buffs = Eligible(draft, draft.infinite.runBuffs, tier.rarity, null, stock: true);
            if (buffs.Count > 0) pools.Add((tier, buffs));
        }
        pools.Sort((a, b) => a.tier.rarity.CompareTo(b.tier.rarity));
        var result = new List<InfiniteMerchantOffer>();
        while (result.Count < settings.offerCount && pools.Count > 0)
        {
            double total = 0d;
            foreach (var pool in pools) total += pool.tier.weight;
            double value = random.Unit() * total;
            int index = 0;
            while (index < pools.Count - 1 && (value -= pools[index].tier.weight) >= 0d) index++;
            var (tier, buffs) = pools[index];
            var definition = RunBuffCatalog.DrawUniform(buffs, ref random);
            result.Add(new InfiniteMerchantOffer { buffId = definition.Id, price = tier.offerPrice });
            buffs.Remove(definition);
            if (buffs.Count == 0) pools.RemoveAt(index);
        }
        return result;
    }

    private List<RunBuffDefinition> Eligible(WaveCheckpointData draft, RunBuffState state, ContentRarity rarity,
        string excluded, bool stock = false)
        => catalog.BuildSelectionPool(rarity, definition => definition.Id != excluded
            && (!stock || settings.AllowsOffer(definition.Id)) && TryAdvance(draft, definition, state, out _));

    private bool TryAdvance(WaveCheckpointData draft, RunBuffDefinition definition, RunBuffState state, out RunBuffState next,
        int selectedSlot = -1)
    {
        next = null;
        var run = draft.infinite;
        if (definition.ShipTargetDescription != null)
        {
            if (selectedSlot < 0) selectedSlot = Array.FindIndex(draft.player.ships, ship => !ship.destroyed);
            if ((uint)selectedSlot >= (uint)draft.player.ships.Length || draft.player.ships[selectedSlot].destroyed) return false;
        }
        return canOffer(definition, state) && catalog.TryAdvance(definition, state, run.runSeed,
            draft.player.ships.Length == 2, run.currentLevelIndex, run.currentLevelIndex, out next, out _, selectedSlot);
    }

    private bool TryReforgeSource(WaveCheckpointData draft, string id, out RunBuffDefinition definition, out RunBuffState removed)
    {
        removed = null;
        return catalog.TryGet(id, out definition)
            && (settings.excludedReforgeIds == null || Array.IndexOf(settings.excludedReforgeIds, id) < 0)
            && catalog.TryRemoveRank(definition, draft.infinite.runBuffs, out removed);
    }

    internal bool TryQuote(WaveCheckpointData draft, InfiniteMerchantCommand command, out int price)
        => TryQuote(draft, command, out price, out _, out _);

    internal LocalizedString ShipTargetDescription(InfiniteMerchantCommand command) => command.Action switch
    {
        InfiniteMerchantAction.Repair => ShipSelection.Text("repair", 1),
        InfiniteMerchantAction.Barrier => ShipSelection.Text("barrier"),
        InfiniteMerchantAction.Buy or InfiniteMerchantAction.Upgrade or InfiniteMerchantAction.Reforge
            => catalog.TryGet(command.Id, out var definition) ? definition.ShipTargetDescription : null,
        _ => null
    };

    internal bool CanTarget(WaveCheckpointData draft, InfiniteMerchantCommand command, ParentShip ship)
        => ship != null && !ship.IsDestroyed
            && (!catalog.TryGet(command.Id, out var definition) || definition.CanTargetShip(ship))
            && TryQuote(draft, new InfiniteMerchantCommand(command.Action, command.Id, ship.RunSlot), out _);

    private bool TryQuote(WaveCheckpointData draft, InfiniteMerchantCommand command, out int price,
        out RunBuffState next, out InfiniteMerchantReforge reforge)
    {
        price = 0;
        next = null;
        reforge = null;
        var run = draft.infinite;
        var visit = run.activeMerchant;
        if (visit == null) return false;
        if (!string.IsNullOrEmpty(visit.selectedReforge) && command.Action is not
            (InfiniteMerchantAction.Reforge or InfiniteMerchantAction.CancelReforge)) return false;
        string id = command.Id;
        switch (command.Action)
        {
            case InfiniteMerchantAction.Buy:
                var offer = visit.offers.Find(item => item.buffId == id);
                if (offer == null || offer.bought || !catalog.TryGet(id, out var item)) return false;
                price = offer.price;
                return TryAdvance(draft, item, run.runBuffs, out next, command.Slot);
            case InfiniteMerchantAction.Upgrade:
                if (!settings.upgrade.enabled || visit.upgradesLeft == 0 || !catalog.TryGet(id, out var owned)) return false;
                int rank = run.runBuffs?.GetLevel(id) ?? 0;
                var tier = settings.Get(owned.Rarity);
                if (rank == 0 || tier == null) return false;
                long upgradePrice = (long)tier.upgradeBase + (long)(rank - 1) * tier.upgradePerRank + settings.upgrade.price;
                if (upgradePrice > int.MaxValue) return false;
                price = (int)upgradePrice;
                return TryAdvance(draft, owned, run.runBuffs, out next, command.Slot);
            case InfiniteMerchantAction.StartReforge:
                if (!settings.reforge.enabled || visit.reforgesLeft == 0 || !TryReforgeSource(draft, id, out var source, out var removed))
                    return false;
                reforge = visit.reforges.Find(entry => entry.source == id);
                if (reforge != null)
                {
                    price = reforge.price;
                    return reforge.options.Exists(option => catalog.TryGet(option, out var candidate)
                        && candidate.Rarity == source.Rarity && TryAdvance(draft, candidate, removed, out _));
                }
                var rarity = settings.Get(source.Rarity);
                if (rarity == null || (long)settings.reforge.price + rarity.reforgePrice > int.MaxValue) return false;
                price = settings.reforge.price + rarity.reforgePrice;
                var candidates = Eligible(draft, removed, source.Rarity, id);
                if (candidates.Count == 0) return false;
                reforge = new InfiniteMerchantReforge { source = id, price = price };
                int sourceSeed = 17;
                foreach (char character in id) sourceSeed = unchecked(sourceSeed * 31 + character);
                var random = Stream(run, visit.nodeId, visit.reforgesLeft, 0x4D45524348524546UL ^ (uint)sourceSeed);
                while (reforge.options.Count < settings.reforgeChoiceCount && candidates.Count > 0)
                {
                    var selected = RunBuffCatalog.DrawUniform(candidates, ref random);
                    reforge.options.Add(selected.Id);
                    candidates.Remove(selected);
                }
                return true;
            case InfiniteMerchantAction.Reforge:
                if (!settings.reforge.enabled || visit.reforgesLeft == 0 || string.IsNullOrEmpty(visit.selectedReforge)) return false;
                reforge = visit.reforges.Find(entry => entry.source == visit.selectedReforge);
                if (reforge == null || !reforge.options.Contains(id)
                    || !TryReforgeSource(draft, reforge.source, out var original, out var withoutOriginal)
                    || !catalog.TryGet(id, out var replacement) || original.Rarity != replacement.Rarity) return false;
                price = reforge.price;
                return TryAdvance(draft, replacement, withoutOriginal, out next, command.Slot);
            case InfiniteMerchantAction.Repair:
            case InfiniteMerchantAction.Barrier:
                if (command.Slot < 0)
                {
                    for (int i = 0; i < draft.player.ships.Length; i++)
                        if (TryQuote(draft, new InfiniteMerchantCommand(command.Action, slot: i), out price))
                            return true;
                    return false;
                }
                if ((uint)command.Slot >= (uint)draft.player.ships.Length) return false;
                var ship = draft.player.ships[command.Slot];
                if (ship.destroyed || ship.health <= 0f) return false;
                bool repair = command.Action == InfiniteMerchantAction.Repair;
                var service = repair ? settings.repair : settings.barrier;
                price = service.price;
                return service.enabled && (repair
                    ? visit.repairsLeft > 0 && ship.health < ship.maxHealth * catalog.GetModifiers(run.runBuffs).Hull
                    : visit.barriersLeft > 0 && ship.permanentBarrier + 1f - ship.permanentBarrier == 1f);
            case InfiniteMerchantAction.Refresh:
                price = settings.refresh.price;
                if (!settings.refresh.enabled || visit.refreshesLeft == 0 || visit.refreshes == int.MaxValue || settings.offerCount == 0)
                    return false;
                foreach (var buff in catalog.Definitions)
                    if (settings.Get(buff.Rarity)?.weight > 0 && settings.AllowsOffer(buff.Id)
                        && TryAdvance(draft, buff, run.runBuffs, out _)) return true;
                return false;
            case InfiniteMerchantAction.CancelReforge:
                return !string.IsNullOrEmpty(visit.selectedReforge);
            case InfiniteMerchantAction.Leave:
                return true;
            default:
                return false;
        }
    }

    internal bool Apply(WaveCheckpointData draft, ResourceSaveData money, InfiniteMerchantCommand command)
    {
        if (command.Slot < 0 && command.Action is (InfiniteMerchantAction.Repair or InfiniteMerchantAction.Barrier)) return false;
        var run = draft.infinite;
        var visit = run.activeMerchant;
        if (visit == null || visit.revision == int.MaxValue
            || !TryQuote(draft, command, out int price, out var next, out var reforge) || money.metal < price) return false;
        switch (command.Action)
        {
            case InfiniteMerchantAction.Buy:
                visit.offers.Find(item => item.buffId == command.Id).bought = true;
                break;
            case InfiniteMerchantAction.Upgrade:
                visit.upgradesLeft--;
                break;
            case InfiniteMerchantAction.Repair:
                var ship = draft.player.ships[command.Slot];
                ship.health = Mathf.Min(ship.health + 1f, ship.maxHealth * catalog.GetModifiers(run.runBuffs).Hull);
                visit.repairsLeft--;
                break;
            case InfiniteMerchantAction.Barrier:
                draft.player.ships[command.Slot].permanentBarrier += 1f;
                visit.barriersLeft--;
                break;
            case InfiniteMerchantAction.Refresh:
                visit.refreshes++;
                visit.refreshesLeft--;
                visit.offers = MakeStock(draft, visit);
                if (visit.offers.Count == 0) return false;
                break;
            case InfiniteMerchantAction.StartReforge:
                if (!visit.reforges.Contains(reforge)) visit.reforges.Add(reforge);
                visit.selectedReforge = command.Id;
                price = 0;
                break;
            case InfiniteMerchantAction.CancelReforge:
                visit.selectedReforge = null;
                break;
            case InfiniteMerchantAction.Reforge:
                visit.reforgesLeft--;
                visit.selectedReforge = null;
                visit.reforges.Clear();
                break;
            case InfiniteMerchantAction.Leave:
                run.sector.CompleteVisit();
                run.activeMerchant = null;
                break;
        }
        if (next != null)
        {
            var previous = catalog.GetModifiers(run.runBuffs);
            var current = catalog.GetModifiers(next);
            draft.player.ScaleAbilityRecovery(previous.AbilityCooldown, current.AbilityCooldown);
            foreach (var ship in draft.player.ships) ship.ApplyBetweenBattleBuffs(next, previous, current);
            run.runBuffs = next;
        }
        if (!PlayerResourceWallet.TryApplyDelta(money, -price, 0, 0, out _)) return false;
        visit.revision++;
        return true;
    }
}

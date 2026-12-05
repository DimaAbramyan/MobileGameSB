using System;
using System.Collections.Generic;
using UnityEngine;

internal enum InfiniteMerchantTab { Buffs, Repair, Services }

internal readonly struct InfiniteMerchantRow
{
    internal readonly string Title, Details, Button;
    internal readonly Sprite Icon;
    internal readonly bool Available, Confirm;
    internal readonly InfiniteMerchantCommand Command;

    internal InfiniteMerchantRow(string title, string details, string button, Sprite icon,
        InfiniteMerchantCommand command, bool available, bool confirm)
    { Title = title; Details = details; Button = button; Icon = icon; Command = command; Available = available; Confirm = confirm; }
}

internal sealed class InfiniteMerchantPresentation
{
    private readonly InfiniteModeConfig config;
    private readonly InfiniteMerchantShop shop;
    private readonly WaveCheckpointData data;
    private readonly int metal;
    private readonly bool preview;
    private readonly Func<SaveData, (string name, Sprite icon)> shipInfo;
    internal bool ChoosingReforge => !string.IsNullOrEmpty(data.infinite.activeMerchant.selectedReforge);
    internal string Metal => Format("metal", metal);
    internal string ShipSummary
    {
        get
        {
            var ships = new List<string>();
            foreach (var ship in data.player.ships)
                ships.Add(ShipTitle(ship.slot).name + " · " + Health(ship));
            return string.Join("  /  ", ships);
        }
    }

    internal InfiniteMerchantPresentation(InfiniteModeConfig config, InfiniteMerchantShop shop, WaveCheckpointData data, int metal,
        Func<SaveData, (string name, Sprite icon)> shipInfo, bool preview)
    { this.config = config; this.shop = shop; this.data = data; this.metal = metal; this.shipInfo = shipInfo; this.preview = preview; }

    internal List<InfiniteMerchantRow> Rows(InfiniteMerchantTab tab, bool browsingReforge)
    {
        var rows = new List<InfiniteMerchantRow>();
        var visit = data.infinite.activeMerchant;
        if (ChoosingReforge)
        {
            var reforge = visit.reforges.Find(entry => entry.source == visit.selectedReforge);
            foreach (string option in reforge.options)
                AddBuff(rows, option, InfiniteMerchantAction.Reforge, "confirm", reforge.price);
            return rows;
        }
        if (browsingReforge)
        {
            if (data.infinite.runBuffs?.buffs != null)
                foreach (var progress in data.infinite.runBuffs.buffs)
                    if (shop.TryQuote(data, new InfiniteMerchantCommand(InfiniteMerchantAction.StartReforge, progress.id), out int price))
                        AddBuff(rows, progress.id, InfiniteMerchantAction.StartReforge, "reforge", price, true, visit.reforgesLeft);
            return rows;
        }
        switch (tab)
        {
            case InfiniteMerchantTab.Buffs:
                foreach (var offer in visit.offers)
                    AddBuff(rows, offer.buffId, InfiniteMerchantAction.Buy, offer.bought ? "sold" : "buy", offer.price, !offer.bought);
                if (config.merchant.refresh.enabled)
                    Add(rows, Text("refresh"), Format("left", visit.refreshesLeft), null,
                        new InfiniteMerchantCommand(InfiniteMerchantAction.Refresh), "refresh", config.merchant.refresh.price);
                break;
            case InfiniteMerchantTab.Repair:
                if (!config.merchant.repair.enabled) break;
                Add(rows, Text("repair"), Format("left", visit.repairsLeft), null,
                    new InfiniteMerchantCommand(InfiniteMerchantAction.Repair), "repairOne", config.merchant.repair.price);
                break;
            case InfiniteMerchantTab.Services:
                if (config.merchant.barrier.enabled)
                    Add(rows, Text("barrier"), Format("left", visit.barriersLeft), null,
                        new InfiniteMerchantCommand(InfiniteMerchantAction.Barrier), "barrier", config.merchant.barrier.price);
                if (data.infinite.runBuffs?.buffs != null)
                    foreach (var progress in data.infinite.runBuffs.buffs)
                    {
                        if (shop.TryQuote(data, new InfiniteMerchantCommand(InfiniteMerchantAction.Upgrade, progress.id), out int upgrade))
                            AddBuff(rows, progress.id, InfiniteMerchantAction.Upgrade, "upgrade", upgrade, true, visit.upgradesLeft);
                    }
                if (config.merchant.reforge.enabled)
                    rows.Add(new InfiniteMerchantRow(Text("reforge"), Format("left", visit.reforgesLeft), Text("reforge"),
                        config.merchant.defaultBuffIcon, new InfiniteMerchantCommand(InfiniteMerchantAction.BrowseReforge),
                        !preview && visit.reforgesLeft > 0, false));
                break;
        }
        return rows;
    }

    private void AddBuff(List<InfiniteMerchantRow> rows, string id, InfiniteMerchantAction action, string label,
        int price, bool eligible = true, int remaining = -1)
    {
        if (!config.runBuffCatalog.TryGet(id, out var definition)) return;
        int current = data.infinite.runBuffs?.GetLevel(id) ?? 0;
        string rarity = InfinitePreparationPanel.Text("fragments.rarity." + definition.Rarity);
        string ranks = action == InfiniteMerchantAction.StartReforge
            ? Format("ranks", current, Mathf.Max(0, current - 1))
            : Format("ranks", current, (long)current + (eligible ? 1 : 0));
        string description = action == InfiniteMerchantAction.StartReforge || !eligible
            ? definition.Description : definition.ShipTargetDescription?.GetLocalizedString()
                ?? definition.OfferDescription(Mathf.Min(current, int.MaxValue - 1));
        string details = rarity + " · " + ranks + "\n" + description;
        if (remaining >= 0) details += "\n" + Format("left", remaining);
        Add(rows, definition.DisplayName, details, definition.Icon != null ? definition.Icon : config.merchant.defaultBuffIcon,
            new InfiniteMerchantCommand(action, id), label, price, eligible);
    }

    private void Add(List<InfiniteMerchantRow> rows, string title, string details, Sprite icon,
        InfiniteMerchantCommand command, string label, int price, bool eligible = true)
    {
        bool available = eligible && !preview && shop.TryQuote(data, command, out _) && metal >= price;
        string button = label == "sold" ? Text(label) : Text(label) + " · " + Format("metal", price);
        rows.Add(new InfiniteMerchantRow(title, details, button, icon, command, available,
            command.Action != InfiniteMerchantAction.StartReforge));
    }

    private (string name, Sprite icon) ShipTitle(int slot)
    {
        if (data.loadouts != null && (uint)slot < (uint)data.loadouts.Length)
        {
            var info = shipInfo(data.loadouts[slot]);
            if (!string.IsNullOrEmpty(info.name)) return info;
        }
        return (Format("ship", slot + 1), null);
    }

    private string Health(ShipRunState ship)
    {
        string hull = Format("hull", Number(ship.health),
            Number(ship.maxHealth * config.runBuffCatalog.GetModifiers(data.infinite.runBuffs).Hull));
        return ship.destroyed ? hull + " · " + Text("destroyed") : hull;
    }
    private static string Number(float value) => value.ToString("0.##");
    internal static string Text(string key) => InfinitePreparationPanel.Text("infinite.merchant." + key);
    private static string Format(string key, params object[] args) => string.Format(Text(key), args);
}

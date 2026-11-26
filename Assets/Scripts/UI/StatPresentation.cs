using System;
using System.Collections.Generic;
using UnityEngine;

public enum StatPresentationMode { Legacy, Summary, SummaryPassive, SummaryActive, DetailedGeneral, DetailedPassive, DetailedActive, DetailedOverview }

[Serializable]
public sealed class StatSummarySettings
{
    public bool overrideExisting;
    public StatDisplaySettings stats = new();
    public StatDisplaySettings passiveStats = new();
    public StatDisplaySettings activeStats = new();
    public StatDescriptionSettings description = new();
    public StatDescriptionSettings passiveDescription = new();
    public StatDescriptionSettings activeDescription = new();
}

[Serializable]
public sealed class ShipDetailedStatSettings
{
    public bool overrideExisting;
    public StatDisplaySettings general = new();
    public StatDisplaySettings passive = new();
    public StatDisplaySettings active = new();
}

/// <summary>Presentation selects bindings; all values still come from StatCatalogBuilder/resolvers.</summary>
public static class StatPresentation
{
    public static Sprite Portrait(CraftContentDefinition content)
    {
        var meta = HangarItemDescriptionView.MetaFor(content);
        Sprite portrait = meta is ShipMetaConfig ship ? ship.DetailedPortraitSprite : (meta as WeaponMetaConfig)?.DetailedPortraitSprite;
        return portrait != null ? portrait : content != null ? content.Icon : null;
    }
    public static StatSummarySettings Summary(ScriptableObject meta) => meta is ShipMetaConfig ship ? ship.Summary
        : meta is WeaponMetaConfig weapon ? weapon.Summary : null;

    public static StatDescriptionSettings Description(ScriptableObject meta, StatDescriptionKind kind, bool summary)
    {
        var brief = Summary(meta);
        if (summary && brief != null && brief.overrideExisting)
            return meta is WeaponMetaConfig ? brief.description : kind == StatDescriptionKind.ActiveAbility
                ? brief.activeDescription : brief.passiveDescription;
        return meta is WeaponMetaConfig weapon ? weapon.Description : meta is ShipMetaConfig ship
            ? kind == StatDescriptionKind.ActiveAbility ? ship.ActiveAbilityDescription : ship.PassiveAbilityDescription : null;
    }

    public static StatDisplaySettings Layout(ScriptableObject meta, StatPresentationMode mode)
    {
        var original = (meta as IStatDisplaySource)?.StatDisplay;
        var brief = Summary(meta);
        if (mode == StatPresentationMode.DetailedOverview)
        {
            if (meta is WeaponMetaConfig weapon)
                return weapon.OverrideDetailedOverview ? weapon.DetailedOverviewStats
                    : brief != null && brief.overrideExisting ? brief.stats : original;
            return Layout(meta, StatPresentationMode.DetailedGeneral);
        }
        if (mode == StatPresentationMode.Legacy) return original;
        if (mode == StatPresentationMode.Summary) return brief != null && brief.overrideExisting ? brief.stats : original;
        if (mode == StatPresentationMode.SummaryPassive) return brief != null && brief.overrideExisting ? brief.passiveStats : null;
        if (mode == StatPresentationMode.SummaryActive) return brief != null && brief.overrideExisting ? brief.activeStats : null;
        if (meta is not ShipMetaConfig ship) return mode == StatPresentationMode.DetailedGeneral ? original : null;
        if (ship.DetailedStats.overrideExisting)
            return mode == StatPresentationMode.DetailedPassive ? ship.DetailedStats.passive
                : mode == StatPresentationMode.DetailedActive ? ship.DetailedStats.active : ship.DetailedStats.general;
        // Compatibility: inline bindings already identify the correct ability without guessing contract names.
        if (mode == StatPresentationMode.DetailedPassive) return FromDescription(ship.PassiveAbilityDescription);
        if (mode == StatPresentationMode.DetailedActive) return FromDescription(ship.ActiveAbilityDescription);
        var general = new StatDisplaySettings();
        CopyUnassigned(original?.baseStats, general.baseStats, ship);
        CopyUnassigned(original?.secondaryStats, general.secondaryStats, ship);
        return general;
    }

    private static void CopyUnassigned(StatDisplayLayout source, StatDisplayLayout target, ShipMetaConfig ship)
    {
        if (source?.rows == null) return;
        foreach (var row in source.rows)
        {
            var result = new StatDisplayRow();
            if (row?.cells != null) foreach (var cell in row.cells)
                if (cell != null && (!cell.useBinding || !Contains(ship.ActiveAbilityDescription, cell) && !Contains(ship.PassiveAbilityDescription, cell)))
                    result.cells.Add(cell);
            if (result.cells.Count > 0) target.rows.Add(result);
        }
    }

    private static bool Contains(StatDescriptionSettings settings, StatDisplayCell cell)
    {
        foreach (var entry in settings.insertions)
            if (entry?.binding != null && entry.binding.sourcePath == cell.sourcePath && entry.binding.statId == cell.statId
                && entry.binding.sourceAsset == cell.sourceAsset) return true;
        return false;
    }

    private static StatDisplaySettings FromDescription(StatDescriptionSettings settings)
    {
        var result = new StatDisplaySettings();
        var seen = new HashSet<string>();
        StatDisplayRow row = null;
        foreach (var entry in settings.insertions)
        {
            var cell = entry?.binding;
            if (cell == null || !cell.useBinding || !seen.Add(cell.sourcePath + "|" + cell.statId)) continue;
            if (row == null || row.cells.Count == 2) { row = new StatDisplayRow(); result.baseStats.rows.Add(row); }
            row.cells.Add(cell);
        }
        return result;
    }
}

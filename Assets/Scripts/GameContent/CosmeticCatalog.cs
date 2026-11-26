using System;
using System.Collections.Generic;
using UnityEngine;

public enum CosmeticType { Any, Trail, Material, Paint }

// A view over the existing definitions, not a second set of appearance assets.
public readonly struct CosmeticItem
{
    public CosmeticItem(CosmeticType type, string id, string name, ContentRarity rarity,
        bool requiresUnlock, UnityEngine.Object asset, Sprite icon)
    { Type = type; LocalId = id; DisplayName = name; Rarity = rarity; RequiresUnlock = requiresUnlock; Asset = asset; Icon = icon; }
    public CosmeticType Type { get; }
    public string LocalId { get; }
    public string ContentId => Key(Type, LocalId);
    public string DisplayName { get; }
    public ContentRarity Rarity { get; }
    public bool RequiresUnlock { get; }
    public UnityEngine.Object Asset { get; }
    public Sprite Icon { get; }
    public static string Key(CosmeticType type, string localId) => $"cosmetic.{type}.{localId}";
}

[CreateAssetMenu(menuName = "Game Content/Cosmetic Catalog")]
public sealed class CosmeticCatalog : ScriptableObject
{
    public PixelTrailCatalog trails;
    public ShipSurfaceCatalog surfaces;
    public ShipPatternCatalog paints;
    [Header("Shared cosmetic rarity palette")]
    public Color commonColor = new(.65f, .68f, .72f);
    public Color rareColor = new(.25f, .6f, 1f);
    public Color epicColor = new(.72f, .36f, 1f);
    public Color legendaryColor = new(1f, .74f, .2f);
    public Color RarityColor(ContentRarity rarity) => rarity switch
    {
        ContentRarity.Rare => rareColor, ContentRarity.Epic => epicColor,
        ContentRarity.Legendary => legendaryColor, _ => commonColor
    };

    public List<CosmeticItem> ReadItems()
    {
        var items = new List<CosmeticItem>();
        if (trails != null && trails.styles != null)
            foreach (var s in trails.styles)
                if (s != null) items.Add(new(CosmeticType.Trail, s.id, s.DisplayName, s.rarity, s.requiresUnlock, s.profile, s.icon));
        if (surfaces != null && surfaces.materials != null)
            foreach (var s in surfaces.materials)
                if (s != null) items.Add(new(CosmeticType.Material, s.id, s.displayName, s.rarity, s.requiresUnlock, s, s.thumbnail));
        if (paints != null && paints.patterns != null)
            foreach (var s in paints.patterns)
                if (s != null) items.Add(new(CosmeticType.Paint, s.id, s.displayName, s.rarity, s.requiresUnlock, s, s.thumbnail));
        return items;
    }

    public bool IsValid(out string error)
    {
        if (trails == null || surfaces == null || paints == null)
        { error = "Assign all three existing appearance catalogs."; return false; }
        if (!trails.IsConfigurationValid(out error) || !surfaces.IsValid(out error) || !paints.IsValid(out error)) return false;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in ReadItems())
            if (!ids.Add(item.ContentId) || !Enum.IsDefined(typeof(ContentRarity), item.Rarity)
                || item.RequiresUnlock && (item.Asset == null || item.Icon == null))
            { error = "Invalid cosmetic metadata, preview or duplicate ID: " + item.ContentId; return false; }
        error = null; return true;
    }
}

using UnityEngine;

public static class CosmeticPresentation
{
    public static string Label(CosmeticItem item, CosmeticCatalog catalog, string state)
    {
        Color color = catalog != null ? catalog.RarityColor(item.Rarity) : Color.white;
        return $"{item.DisplayName}\n<color=#{ColorUtility.ToHtmlStringRGB(color)}>{item.Rarity} · {item.Type}</color>\n{state}";
    }
    public static void Apply(CraftUIButton card, CosmeticItem item, CosmeticCatalog catalog, bool owned, bool selected)
    {
        card.SetShip(Label(item, catalog, selected ? "Selected" : owned ? "Unlocked" : "Locked"), item.Icon);
        card.SetAvailability(owned);
        card.SetSelected(selected);
    }
}

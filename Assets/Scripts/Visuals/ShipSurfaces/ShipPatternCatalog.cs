using System;
using UnityEngine;

[CreateAssetMenu(menuName = "Game Content/Ship Pattern Catalog")]
public sealed class ShipPatternCatalog : ScriptableObject
{
    public ShipPatternDefinition[] patterns = Array.Empty<ShipPatternDefinition>();
    public ShipPatternDefinition Find(string id)
    {
        if (patterns == null) return null;
        foreach (var item in patterns)
            if (item != null && string.Equals(item.id, id, StringComparison.Ordinal)) return item;
        return null;
    }
    public ShipPatternDefinition Resolve(ShipPatternSettings settings) => Find(settings?.patternId) ?? Find("none");
    public bool IsValid(out string error)
    {
        error = null;
        if (Find("none") == null) { error = "Pattern catalog needs None."; return false; }
        for (int i = 0; i < patterns.Length; i++)
        {
            var item = patterns[i];
            if (item == null || string.IsNullOrWhiteSpace(item.id) || (item.UsesColor && item.mask == null))
            { error = "Incomplete ship pattern definition."; return false; }
            for (int j = 0; j < i; j++)
                if (patterns[j].id == item.id) { error = "Duplicate pattern ID: " + item.id; return false; }
        }
        return true;
    }
}

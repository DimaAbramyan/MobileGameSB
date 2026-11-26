using System;
using UnityEngine;

[CreateAssetMenu(menuName = "Game Content/Ship Surface Catalog")]
public sealed class ShipSurfaceCatalog : ScriptableObject
{
    public ShipSurfaceDefinition[] materials = Array.Empty<ShipSurfaceDefinition>();

    public ShipSurfaceDefinition Find(string id)
    {
        if (string.IsNullOrWhiteSpace(id) || materials == null) return null;
        for (int i = 0; i < materials.Length; i++)
            if (materials[i] != null && string.Equals(materials[i].id, id, StringComparison.Ordinal)) return materials[i];
        return null;
    }

    public ShipSurfaceDefinition Resolve(ShipSurfaceSettings settings)
        => Find(settings?.Copy().materialId) ?? Find("matte");

    public bool IsValid(out string error)
    {
        error = null;
        if (Find("matte") == null || Find("matte").effect != ShipSurfaceEffect.Matte)
            error = "Ship surface catalog needs a matte default.";
        if (error != null) return false;
        for (int i = 0; i < materials.Length; i++)
        {
            var definition = materials[i];
            if (definition == null || string.IsNullOrWhiteSpace(definition.id)
                || !Enum.IsDefined(typeof(ShipSurfaceEffect), definition.effect))
            { error = "Invalid ship surface definition."; return false; }
            for (int j = 0; j < i; j++)
                if (materials[j].id == definition.id)
                { error = "Duplicate ship surface id: " + definition.id; return false; }
        }
        return true;
    }
}

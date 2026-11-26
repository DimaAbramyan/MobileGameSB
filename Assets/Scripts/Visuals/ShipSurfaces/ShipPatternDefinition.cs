using System;
using UnityEngine;

[Serializable]
public sealed class ShipPatternSettings
{
    public string patternId = "none";
    public Color color = Color.white;
    public ShipPatternSettings Copy()
    {
        var result = color;
        if (!float.IsFinite(result.r) || !float.IsFinite(result.g) || !float.IsFinite(result.b)) result = Color.white;
        result.a = 1;
        return new ShipPatternSettings { patternId = string.IsNullOrWhiteSpace(patternId) ? "none" : patternId.Trim(), color = result };
    }
}

[CreateAssetMenu(menuName = "Game Content/Ship Pattern")]
public sealed class ShipPatternDefinition : ScriptableObject
{
    public string id;
    public ContentRarity rarity;
    public bool requiresUnlock;
    public string displayName;
    public Texture2D mask;
    public Sprite thumbnail;
    [Range(0, 1)] public float opacity = .65f;
    [Min(.05f), Tooltip("Source sprite pixels per texture pixel. 1 preserves the authored pixel size.")]
    public float pixelScale = 1f;
    public bool UsesColor => id != "none";
}

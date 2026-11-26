using System;
using UnityEngine;

[Serializable]
public sealed class ShipSurfaceSettings
{
    public string materialId = "matte";
    public Color effectColor = new(.65f, .35f, 1f, 1f);

    public ShipSurfaceSettings Copy()
    {
        Color color = effectColor;
        if (!float.IsFinite(color.r) || !float.IsFinite(color.g) || !float.IsFinite(color.b))
            color = new Color(.65f, .35f, 1f, 1f);
        color.a = 1f;
        return new ShipSurfaceSettings
        {
            materialId = string.IsNullOrWhiteSpace(materialId) ? "matte" : materialId.Trim(),
            effectColor = color
        };
    }
}

public enum ShipSurfaceEffect { Matte, Metallic, Satin, Pearlescent, Holographic, Emissive, Carbon }

[CreateAssetMenu(menuName = "Game Content/Ship Surface Material")]
public sealed class ShipSurfaceDefinition : ScriptableObject
{
    public string id;
    public ContentRarity rarity;
    public bool requiresUnlock;
    public string displayName;
    public ShipSurfaceEffect effect;
    public Sprite thumbnail;
    [Range(0f, 1f)] public float intensity = .5f;
    [Min(0f)] public float animationSpeed = .6f;
    [Range(8f, 256f)] public float pixelScale = 64f;
    [Tooltip("Optional grayscale effect coverage in normalized sprite coordinates. White affects the surface, black protects it.")]
    public Texture2D effectMask;
    public bool UsesEffectColor => effect != ShipSurfaceEffect.Matte;
}

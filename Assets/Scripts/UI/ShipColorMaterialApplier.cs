using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class ShipColorMaterialApplier : MonoBehaviour
{
    private static readonly int PrimaryColorId = Shader.PropertyToID("_PrimaryColor");
    private static readonly int SecondaryColorId = Shader.PropertyToID("_SecondaryColor");
    private static readonly int AccentColorId = Shader.PropertyToID("_AccentColor");
    private static readonly int WhiteReferenceId = Shader.PropertyToID("_WhiteReference");
    private static readonly int GrayReferenceId = Shader.PropertyToID("_GrayReference");
    private static readonly int BlueReferenceId = Shader.PropertyToID("_BlueReference");
    private static readonly int MaskId = Shader.PropertyToID("_SpaceShipMask");

    [SerializeField] private Renderer[] targetRenderers = Array.Empty<Renderer>();
    [SerializeField] private Texture colorMask;
    [SerializeField, Tooltip("Use the current Sprite texture as RGB mask. Enable for RGB weapon artwork. Separate hull masks keep this off.")]
    private bool useSpriteTextureAsMask;
    private MaterialPropertyBlock propertyBlock;
    private ShipColorPalette currentPalette;
    private ShipSurfaceDefinition currentSurface;
    private ShipSurfaceSettings currentSurfaceSettings;
    private static readonly int SurfaceModeId = Shader.PropertyToID("_SurfaceMode");
    private static readonly int SurfaceColorId = Shader.PropertyToID("_SurfaceEffectColor");
    private static readonly int SurfaceIntensityId = Shader.PropertyToID("_SurfaceIntensity");
    private static readonly int SurfaceSpeedId = Shader.PropertyToID("_SurfaceSpeed");
    private static readonly int SurfaceScaleId = Shader.PropertyToID("_SurfacePixelScale");
    private static readonly int SurfaceRectId = Shader.PropertyToID("_SurfaceUVRect");
    private static readonly int SurfaceMaskId = Shader.PropertyToID("_SurfaceMask");
    private static readonly int SurfaceYOffsetId = Shader.PropertyToID("_SurfaceYOffset");
    public const float WeaponSurfaceOffsetPixels = 6f;
    private readonly List<ShipColorMaterialApplier> receivers = new();

    private void OnEnable()
    {
        if (targetRenderers != null)
            foreach (var target in targetRenderers)
                if (target is SpriteRenderer spriteRenderer)
                    spriteRenderer.RegisterSpriteChangeCallback(OnSpriteChanged);
        InheritAppearance();
        if (currentSurfaceSettings != null) ApplySurfaceLocal(currentSurface, currentSurfaceSettings);
        if (currentPatternSettings != null) ApplyPatternLocal(currentPattern, currentPatternSettings);
    }
    private void OnDisable()
    {
        if (targetRenderers != null)
            foreach (var target in targetRenderers)
                if (target is SpriteRenderer spriteRenderer)
                    spriteRenderer.UnregisterSpriteChangeCallback(OnSpriteChanged);
    }
    private void OnSpriteChanged(SpriteRenderer renderer)
    {
        if (useSpriteTextureAsMask && currentPalette != null) ApplyLocal(currentPalette);
        if (currentSurfaceSettings != null) ApplySurfaceLocal(currentSurface, currentSurfaceSettings);
        if (currentPatternSettings != null) ApplyPatternLocal(currentPattern, currentPatternSettings);
    }
    private void OnTransformParentChanged() => InheritAppearance();
    private void InheritAppearance()
    {
        Transform ancestor = transform.parent;
        while (ancestor != null)
        {
            if (ancestor.TryGetComponent<ShipColorMaterialApplier>(out var source)
                && (source.currentPalette != null || source.currentSurfaceSettings != null || source.currentPatternSettings != null))
            {
                if (source.currentPalette != null) Apply(source.currentPalette);
                ApplyResolvedSurface(source.currentSurface, source.currentSurfaceSettings ?? new ShipSurfaceSettings());
                ApplyResolvedPattern(source.currentPattern, source.currentPatternSettings ?? new ShipPatternSettings());
                return;
            }
            ancestor = ancestor.parent;
        }
    }
    public void Apply(ShipColorPalette palette)
    {
        if (palette == null) return;
        var snapshot = palette.Clone();
        GetComponentsInChildren(true, receivers);
        foreach (var receiver in receivers) receiver.ApplyLocal(snapshot);
    }
    private void ApplyLocal(ShipColorPalette palette)
    {
        currentPalette = palette;
        propertyBlock ??= new MaterialPropertyBlock();
        if (targetRenderers == null) return;
        foreach (var target in targetRenderers)
        {
            if (target == null || target.sharedMaterial == null) continue;
            Material material = target.sharedMaterial;
            if (!material.HasProperty(PrimaryColorId) || !material.HasProperty(SecondaryColorId) || !material.HasProperty(AccentColorId)) continue;
            target.GetPropertyBlock(propertyBlock);
            propertyBlock.SetColor(PrimaryColorId, palette.primary);
            propertyBlock.SetColor(SecondaryColorId, palette.secondary);
            propertyBlock.SetColor(AccentColorId, palette.accent);
            // Reference colours describe the source artwork, never the player's destination palette.
            CopyReference(material, WhiteReferenceId);
            CopyReference(material, GrayReferenceId);
            CopyReference(material, BlueReferenceId);
            Texture mask = colorMask;
            if (useSpriteTextureAsMask && target is SpriteRenderer spriteRenderer && spriteRenderer.sprite != null)
                mask = spriteRenderer.sprite.texture;
            if (mask != null && material.HasProperty(MaskId)) propertyBlock.SetTexture(MaskId, mask);
            target.SetPropertyBlock(propertyBlock);
        }
    }
    public void ApplySurface(ShipSurfaceCatalog catalog, ShipSurfaceSettings settings)
    {
        var snapshot = settings?.Copy() ?? new ShipSurfaceSettings();
        var definition = catalog != null ? catalog.Resolve(snapshot) : null;
        ApplyResolvedSurface(definition, snapshot);
    }

    private void ApplyResolvedSurface(ShipSurfaceDefinition definition, ShipSurfaceSettings settings)
    {
        GetComponentsInChildren(true, receivers);
        foreach (var receiver in receivers)
            receiver.ApplySurfaceLocal(definition, settings);
    }

    private void ApplySurfaceLocal(ShipSurfaceDefinition definition, ShipSurfaceSettings settings)
    {
        currentSurface = definition;
        currentSurfaceSettings = settings;
        propertyBlock ??= new MaterialPropertyBlock();
        if (targetRenderers == null) return;
        foreach (var target in targetRenderers)
        {
            if (target == null || target.sharedMaterial == null || !target.sharedMaterial.HasProperty(SurfaceModeId)) continue;
            target.GetPropertyBlock(propertyBlock);
            propertyBlock.SetFloat(SurfaceModeId, definition != null ? (int)definition.effect : 0);
            propertyBlock.SetColor(SurfaceColorId, settings.effectColor);
            propertyBlock.SetFloat(SurfaceIntensityId, definition != null ? Mathf.Clamp01(definition.intensity) : 0);
            propertyBlock.SetFloat(SurfaceSpeedId, definition != null ? Mathf.Max(0, definition.animationSpeed) : 0);
            propertyBlock.SetFloat(SurfaceScaleId, definition != null ? Mathf.Max(8, definition.pixelScale) : 64);
            propertyBlock.SetTexture(SurfaceMaskId, definition != null && definition.effectMask != null
                ? definition.effectMask : Texture2D.whiteTexture);
            Vector4 rect = new Vector4(0, 0, 1, 1);
            float spriteHeight = definition != null ? Mathf.Max(8, definition.pixelScale) : 64;
            if (target is SpriteRenderer sprite && sprite.sprite != null)
            {
                spriteHeight = Mathf.Max(1, sprite.sprite.rect.height);
                Vector2 min = Vector2.one, max = Vector2.zero;
                foreach (var uv in sprite.sprite.uv)
                { min = Vector2.Min(min, uv); max = Vector2.Max(max, uv); }
                rect = new Vector4(min.x, min.y, max.x - min.x, max.y - min.y);
            }
            propertyBlock.SetVector(SurfaceRectId, rect);
            propertyBlock.SetFloat(SurfaceYOffsetId, target.GetComponentInParent<Weapon>() != null
                ? WeaponSurfaceOffsetPixels / spriteHeight : 0f);
            target.SetPropertyBlock(propertyBlock);
        }
    }

    private void CopyReference(Material material, int id)
    {
        if (material.HasProperty(id)) propertyBlock.SetColor(id, material.GetColor(id));
    }
    public void SetVisible(bool visible)
    {
        if (targetRenderers == null) return;
        foreach (var renderer in targetRenderers)
            if (renderer != null) renderer.enabled = visible;
    }

    public static ShipColorMaterialApplier ForShip(GameObject ship)
    {
        if (!ship.TryGetComponent<ShipColorMaterialApplier>(out var applier))
        {
            applier = ship.AddComponent<ShipColorMaterialApplier>();
            var hullRenderers = new List<Renderer>();
            foreach (var renderer in ship.GetComponentsInChildren<SpriteRenderer>(true))
                if (renderer.GetComponentInParent<Weapon>() == null && renderer.sharedMaterial != null
                    && renderer.sharedMaterial.HasProperty(PrimaryColorId))
                    hullRenderers.Add(renderer);
            applier.targetRenderers = hullRenderers.ToArray();
            // AddComponent invokes OnEnable before the runtime targets are assigned.
            if (applier.isActiveAndEnabled)
                foreach (var renderer in applier.targetRenderers)
                    if (renderer is SpriteRenderer spriteRenderer)
                        spriteRenderer.RegisterSpriteChangeCallback(applier.OnSpriteChanged);
        }
        return applier;
    }
    public static void ApplyOwner(GameObject weapon, ParentShip owner)
    {
        if (owner == null || !owner.TryGetComponent<ShipColorMaterialApplier>(out var source)) return;
        var surface = source.currentSurfaceSettings ?? new ShipSurfaceSettings();
        foreach (var receiver in weapon.GetComponentsInChildren<ShipColorMaterialApplier>(true))
        {
            if (source.currentPalette != null) receiver.ApplyLocal(source.currentPalette);
            receiver.ApplySurfaceLocal(source.currentSurface, surface);
            receiver.ApplyPatternLocal(source.currentPattern, source.currentPatternSettings ?? new ShipPatternSettings());
        }
    }
}

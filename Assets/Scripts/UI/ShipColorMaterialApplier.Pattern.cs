using UnityEngine;

public sealed partial class ShipColorMaterialApplier
{
    [Header("Weapon Pattern (source sprite pixels)")]
    [SerializeField] private Vector2 weaponPatternOffsetPixels = new(0, 6.5f);
    [SerializeField, Min(.05f)] private float weaponPatternScale = 1f;
    private ShipPatternDefinition currentPattern;
    private ShipPatternSettings currentPatternSettings;
    private static readonly int PatternEnabledId = Shader.PropertyToID("_PatternEnabled");
    private static readonly int PatternColorId = Shader.PropertyToID("_PatternColor");
    private static readonly int PatternTextureId = Shader.PropertyToID("_PatternTex");
    private static readonly int PatternTransformId = Shader.PropertyToID("_PatternTransform");
    private static readonly int PatternSizeId = Shader.PropertyToID("_PatternSpriteSize");

    public void ApplyPattern(ShipPatternCatalog catalog, ShipPatternSettings settings)
    {
        var snapshot = settings?.Copy() ?? new ShipPatternSettings();
        ApplyResolvedPattern(catalog != null ? catalog.Resolve(snapshot) : null, snapshot);
    }
    private void ApplyResolvedPattern(ShipPatternDefinition definition, ShipPatternSettings settings)
    {
        GetComponentsInChildren(true, receivers);
        foreach (var receiver in receivers) receiver.ApplyPatternLocal(definition, settings);
    }
    private void ApplyPatternLocal(ShipPatternDefinition definition, ShipPatternSettings settings)
    {
        currentPattern = definition;
        currentPatternSettings = settings;
        propertyBlock ??= new MaterialPropertyBlock();
        if (targetRenderers == null) return;
        foreach (var target in targetRenderers)
        {
            if (target == null || target.sharedMaterial == null || !target.sharedMaterial.HasProperty(PatternEnabledId)) continue;
            bool weapon = target.GetComponentInParent<Weapon>() != null;
            var offset = weapon ? weaponPatternOffsetPixels : Vector2.zero;
            float scale = Mathf.Max(.05f, definition != null ? definition.pixelScale : 1) * (weapon ? Mathf.Max(.05f, weaponPatternScale) : 1);
            var size = new Vector4(1, 1, 0, 0);
            if (target is SpriteRenderer sprite && sprite.sprite != null)
                size = new Vector4(sprite.sprite.rect.width, sprite.sprite.rect.height, 0, 0);
            target.GetPropertyBlock(propertyBlock);
            propertyBlock.SetFloat(PatternEnabledId, definition != null && definition.UsesColor && definition.mask != null ? 1 : 0);
            propertyBlock.SetColor(PatternColorId, settings.color);
            propertyBlock.SetTexture(PatternTextureId, definition != null && definition.mask != null ? definition.mask : Texture2D.blackTexture);
            propertyBlock.SetVector(PatternSizeId, size);
            propertyBlock.SetVector(PatternTransformId, new Vector4(offset.x, offset.y, scale, definition != null ? Mathf.Clamp01(definition.opacity) : 0));
            propertyBlock.SetVector(SurfaceRectId, SpriteUVRect(target));
            target.SetPropertyBlock(propertyBlock);
        }
    }
    private static Vector4 SpriteUVRect(Renderer target)
    {
        if (!(target is SpriteRenderer sprite) || sprite.sprite == null) return new Vector4(0, 0, 1, 1);
        Vector2 min = Vector2.one, max = Vector2.zero;
        foreach (var uv in sprite.sprite.uv) { min = Vector2.Min(min, uv); max = Vector2.Max(max, uv); }
        return new Vector4(min.x, min.y, max.x - min.x, max.y - min.y);
    }
}

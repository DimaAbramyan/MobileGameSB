using System;
using UnityEngine;
using UnityEngine.Localization;

[Serializable] public sealed class ShipTrailSettings
{
    public string styleId = "none";
    public Color baseColor = new Color(1,.188f,.188f,1);
    public ShipTrailSettings Copy() => new ShipTrailSettings { styleId = string.IsNullOrEmpty(styleId) ? "none" : styleId, baseColor = baseColor };
}
[Serializable] public sealed class PixelTrailStyle
{
    public string id;
    public ContentRarity rarity;
    [Tooltip("Off preserves access to legacy cosmetics. New reward items use On.")]
    public bool requiresUnlock;
    public LocalizedString title = new LocalizedString();
    public string fallbackName;
    public Sprite icon;
    public PixelTrailProfile profile;
    public string DisplayName => title != null && !title.IsEmpty
        && UnityEngine.Localization.Settings.LocalizationSettings.InitializationOperation.IsDone
        && UnityEngine.Localization.Settings.LocalizationSettings.SelectedLocale != null
        ? title.GetLocalizedString() : fallbackName;
}
[CreateAssetMenu(menuName="Game Content/Pixel Trail Catalog")]
public sealed class PixelTrailCatalog : ScriptableObject
{
    public PixelTrailStyle[] styles = Array.Empty<PixelTrailStyle>();
    public PixelTrailStyle Find(string id)
    {
        if (styles == null) return null;
        for (int i = 0; i < styles.Length; i++)
            if (styles[i] != null && styles[i].id == id) return styles[i];
        return null;
    }

    public bool IsConfigurationValid(out string error)
    {
        error = null;
        if (styles == null || Find("none") == null || Find("none").profile != null)
            error = "Trail catalog requires a 'none' entry without a profile.";
        if (error != null) return false;
        for (int i = 0; i < styles.Length; i++)
        {
            var style = styles[i];
            if (style == null || string.IsNullOrWhiteSpace(style.id))
                error = "Trail catalog contains an empty entry or id.";
            else if (style.id != "none" && (style.profile == null || !style.profile.IsValid
                || style.profile.paletteMode != PixelTrailPaletteMode.Generated))
                error = $"Trail '{style.id}' needs a valid Generated palette profile.";
            else
                for (int j = 0; j < i; j++)
                    if (styles[j].id == style.id) error = $"Duplicate trail id '{style.id}'.";
            if (error != null) return false;
        }
        return true;
    }
}

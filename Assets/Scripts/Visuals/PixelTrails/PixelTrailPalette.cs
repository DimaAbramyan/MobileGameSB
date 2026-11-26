using System;
using UnityEngine;

public enum PixelTrailPaletteMode { Preset, Generated }

[Serializable]
public sealed class PixelTrailPaletteSettings
{
    [Range(1, 14)] public int baseIndex = 7;
    [Range(0, 1)] public float startBrightness = 1;
    [Range(0, 1)] public float endBrightness = .08f;
    [Range(0, 1)] public float startSaturation = .15f;
    [Range(0, 1)] public float endSaturation = .65f;
    [Range(.1f, 4)] public float brightnessPower = 1;
}

/// <summary>Immutable, byte-exact effective colors. Hash collisions still compare every RGBA entry.</summary>
public sealed class PixelTrailPalette : IEquatable<PixelTrailPalette>
{
    private readonly Color32[] colors;
    private readonly int hash;
    public int Count => 16;
    public Color32 this[int index] => colors[index];
    private PixelTrailPalette(Color32[] values)
    {
        colors = values;
        unchecked { int h = 17; for (int i = 0; i < 16; i++) { var c = values[i]; h = h * 31 + c.r; h = h * 31 + c.g; h = h * 31 + c.b; h = h * 31 + c.a; } hash = h; }
    }
    public static PixelTrailPalette Create(PixelTrailProfile profile, Color? chosenColor = null)
    {
        var values = new Color32[16];
        if (profile.paletteMode == PixelTrailPaletteMode.Preset)
            for (int i = 0; i < 16; i++) values[i] = profile.palette[i];
        else
        {
            // Color32 is the renderer's effective precision, including the base color and alpha.
            Color32 bytes = chosenColor ?? profile.baseColor;
            Color baseColor = bytes;
            Color.RGBToHSV(baseColor, out float hue, out float saturation, out float value);
            var s = profile.paletteGeneration ?? new PixelTrailPaletteSettings();
            int pivot = Mathf.Clamp(s.baseIndex, 1, 14);
            for (int i = 0; i < 16; i++)
            {
                float t = i <= pivot ? i / (float)pivot : (i - pivot) / (float)(15 - pivot);
                t = Mathf.Pow(t, Mathf.Clamp(s.brightnessPower, .1f, 4));
                float v = i <= pivot ? Mathf.Lerp(Mathf.Max(value, s.startBrightness), value, t) : Mathf.Lerp(value, Mathf.Min(value, s.endBrightness), t);
                float sat = i <= pivot ? Mathf.Lerp(saturation * s.startSaturation, saturation, t) : Mathf.Lerp(saturation, saturation * s.endSaturation, t);
                Color c = Color.HSVToRGB(hue, Mathf.Clamp01(sat), Mathf.Clamp01(v)); c.a = baseColor.a; values[i] = c;
            }
            values[pivot] = bytes;
        }
        return new PixelTrailPalette(values);
    }
    public bool Equals(PixelTrailPalette other)
    {
        if (ReferenceEquals(this, other)) return true;
        if (other == null) return false;
        for (int i = 0; i < 16; i++) if (!colors[i].Equals(other.colors[i])) return false;
        return true;
    }
    public override bool Equals(object obj) => obj is PixelTrailPalette other && Equals(other);
    public override int GetHashCode() => hash;
}

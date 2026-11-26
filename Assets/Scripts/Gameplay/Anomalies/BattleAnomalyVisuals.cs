using System;
using UnityEngine;

/// <summary>Small point-filtered sprites shared by the bounded effect pools and editor preview.</summary>
public sealed class BattleAnomalyVisuals : IDisposable
{
    private const int Size = 32;
    private readonly Sprite[] sprites = new Sprite[10];

    public Sprite Nebula(NebulaShape shape) => Get((int)shape);
    public Sprite Meteor(int variant) => Get(3 + variant);
    public Sprite Warning => Get(6);
    public Sprite Burst => Get(7);
    public Sprite MeteorOutline => Get(8);
    public Sprite Portal => Get(9);

    private Sprite Get(int index)
    {
        if (sprites[index] != null) return sprites[index];
        var pixels = new Color32[Size * Size];
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
                pixels[y * Size + x] = Pixel(index, x, y);
        var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave
        };
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        var sprite = Sprite.Create(texture, new Rect(0, 0, Size, Size), new Vector2(.5f, .5f), Size, 0, SpriteMeshType.FullRect);
        sprite.hideFlags = HideFlags.HideAndDontSave;
        return sprites[index] = sprite;
    }

    private static Color32 Pixel(int style, int x, int y)
    {
        float px = (x + .5f) * (2f / Size) - 1f;
        float py = (y + .5f) * (2f / Size) - 1f;
        float distance = style == (int)NebulaShape.Box ? Mathf.Max(Mathf.Abs(px), Mathf.Abs(py)) : px * px + py * py;
        if (distance > 1f) return default;
        int noise = ((x / 2 * 31 + y / 2 * 79 + style * 23) ^ (x / 2 * y / 2 * 11)) & 31;
        if (style < 3)
        {
            if (distance > .84f) return ((x + y) / 3 & 1) == 0
                ? new Color32(111, 190, 229, 130) : new Color32(168, 116, 240, 85);
            if (noise == 1) return new Color32(147, 210, 242, 82);
            byte tint = (byte)(noise + 31 + 16 * Mathf.Sin((px + py) * 7f));
            return new Color32((byte)(tint + 62), tint, 168, (byte)(24 + noise));
        }
        if (style == 6)
            return distance >= .55f && ((x + y) / 3 & 1) == 0 ? new Color32(255, 207, 124, 230) : default;
        if (style == 7)
            return (noise % 5 == 0 || Mathf.Abs(px) < .13f || Mathf.Abs(py) < .13f) && distance > .07f
                ? new Color32(255, (byte)(137 + noise * 3), 89, 224) : default;
        if (style == 9)
        {
            if (distance > .79f) return new Color32(137, 232, 255, 255);
            if (distance > .57f) return new Color32(92, 85, 234, 210);
            bool diamond = Mathf.Abs(Mathf.Abs(px) + Mathf.Abs(py) - .27f) < .075f;
            return diamond ? new Color32(193, 239, 255, 215) : default;
        }
        if (style == 8) return distance > .79f ? new Color32(255, 188, 119, 248) : default;
        float contour = .68f + .17f * Mathf.Sin(Mathf.Atan2(py, px) * (style + 1) + style);
        if (distance > contour) return default;
        int grain = noise * 2 + (py - px > .25f ? 40 : 0) + (style - 3) * 12;
        if (distance > contour - .19f) return new Color32(237, 149, 102, 255);
        if ((x + y * 2 + style * 3) % 23 < 4) grain /= 2;
        return new Color32((byte)(66 + grain), (byte)(46 + grain), (byte)(58 + grain), 255);
    }

    public void Dispose()
    {
        foreach (var sprite in sprites)
        {
            if (sprite == null) continue;
            Destroy(sprite.texture);
            Destroy(sprite);
        }
    }

    internal static void Destroy(UnityEngine.Object item)
    {
        if (item == null) return;
        if (Application.isPlaying) UnityEngine.Object.Destroy(item);
        else UnityEngine.Object.DestroyImmediate(item);
    }
}

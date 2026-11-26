using UnityEngine;

/// <summary>Small bitmap masks compiled into batched quads. No textures, TMP, per-element objects or materials.</summary>
public static class PixelTrailVisualTemplates
{
    private static readonly byte[][] masks = {
        new byte[] { 7, 5, 5, 5, 7 },          // 0: binary zero (3 x 5)
        new byte[] { 2, 6, 2, 2, 7 },          // 1: binary one
        new byte[] { 7, 5, 7 },                // 2: square packet
        new byte[] { 15, 15 },                 // 3: short data block
        new byte[] { 4, 14, 31, 31, 14, 4 },   // 4: diamond
        new byte[] { 2, 6, 14, 14, 6, 4, 4 },  // 5: shard
        new byte[] { 14, 31, 31, 31, 31, 14 }, // 6: prism
        new byte[] { 14, 31, 21, 31, 31, 31, 21 }, // 7: ghost A, holes for eyes
        new byte[] { 14, 31, 21, 31, 31, 31, 10 }  // 8: ghost B
    };
    public static int Width(int shape) => shape < 3 ? 3 : shape == 3 ? 4 : 5;
    public static int Height(int shape) => masks[shape].Length;
    public static bool Contains(int shape, int x, int y) => (masks[shape][y] & (1 << (Width(shape) - x - 1))) != 0;
}

public sealed partial class PixelTrailVisualBuffer
{
    private void DrawArc(PixelTrailRenderer r, Element e, Vector2 position, float age)
    {
        var a = settings.electric; float size = PixelSize;
        uint tick = (uint)Mathf.FloorToInt(age * a.shapeRefreshRate / modifiers.Lifetime);
        Vector2 side = Vector2.Perpendicular(e.Direction);
        Vector2 previous = position;
        bool flash = age < e.Lifetime * .22f;
        int color = Mathf.Max(0, r.VisualPaletteIndex(age / e.Lifetime) - (flash ? a.flashIntensity : 1));
        for (int i = 1; i <= a.segments; i++)
        {
            uint seed = Hash(e.Seed ^ (uint)(i * 9176) ^ tick * 104729u);
            float jitter = i == a.segments ? 0 : (Unit(seed) * 2 - 1) * a.arcLength * .32f * modifiers.Width;
            Vector2 point = position + e.Direction * (a.arcLength * i / (float)a.segments * size) + side * (jitter * size);
            DrawPixelLine(r, previous, point, size, color);
            if (Unit(Hash(seed)) < a.branchProbability)
            {
                float sign = (seed & 1) == 0 ? -1 : 1;
                Vector2 end = point + (side * sign * .65f + e.Direction * .35f) * (a.arcLength * .35f * size * modifiers.Width);
                DrawPixelLine(r, point, end, size, Mathf.Min(15, color + 4));
            }
            previous = point;
        }
        if (flash)
        {
            r.AddVisualPixel(position + Vector2.right * size, size, 0);
            r.AddVisualPixel(position + Vector2.left * size, size, 0);
            r.AddVisualPixel(position + Vector2.up * size, size, 0);
            r.AddVisualPixel(position + Vector2.down * size, size, 0);
        }
    }
    private static void DrawPixelLine(PixelTrailRenderer r, Vector2 from, Vector2 to, float size, int color)
    {
        Vector2Int a = PixelTrailBuffer.ToGrid(from, size), b = PixelTrailBuffer.ToGrid(to, size);
        int dx = Mathf.Abs(b.x - a.x), dy = Mathf.Abs(b.y - a.y), sx = a.x < b.x ? 1 : -1, sy = a.y < b.y ? 1 : -1;
        int error = dx - dy;
        // Length and subdivision are authored/clamped, and the mesh budget is shared.
        for (int step = 0; step < 128 && r.RemainingVisualQuads > 0; step++)
        {
            r.AddVisualPixel(((Vector2)a + Vector2.one * .5f) * size, size, color);
            if (a == b) break;
            int twice = error * 2;
            if (twice > -dy) { error -= dy; a.x += sx; }
            if (twice < dx) { error += dx; a.y += sy; }
        }
    }
    private void DrawCrystal(PixelTrailRenderer r, Element e, Vector2 position, float age)
    {
        var c = settings.crystal; float split = c.breakupDelay * modifiers.Lifetime;
        float size = PixelSize * c.fragmentSize;
        if (age < split)
        {
            int shape = 4 + ChooseFlag((int)c.shapeVariants, 3, e.Seed);
            float angle = Mathf.Round((Unit(e.Seed) * 90 + age * c.rotationSpeed * modifiers.ParticleSpeed) / 45) * 45 * Mathf.Deg2Rad;
            DrawMask(r, shape, position, size, Mathf.Sin(angle), Mathf.Cos(angle), r.VisualPaletteIndex(age / e.Lifetime), e.Seed, 0, 255, true);
            return;
        }
        float elapsed = age - split;
        for (int i = 0; i < c.secondaryParticleCount && r.RemainingVisualQuads > 0; i++)
        {
            uint seed = Hash(e.Seed + (uint)(i * 6571));
            float angle = Unit(seed) * Mathf.PI * 2;
            Vector2 axis = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            Vector2 fragment = position + axis * (size + elapsed * c.secondarySpeed * modifiers.ParticleSpeed * (.5f + Unit(Hash(seed))));
            float dissolve = elapsed / (c.secondaryLifetime * modifiers.Lifetime);
            if (Unit(Hash(seed + 1)) < dissolve) continue;
            int palette = r.VisualPaletteIndex(age / e.Lifetime) + (i & 1) * 2;
            r.AddVisualPixel(fragment, PixelSize, palette);
            if ((seed & 3) == 0) r.AddVisualPixel(fragment + Vector2.up * PixelSize, PixelSize, palette + 2);
        }
    }
    private void DrawDigital(PixelTrailRenderer r, Element e, Vector2 position, float age)
    {
        var d = settings.digital; float size = PixelSize;
        int shape = ChooseFlag((int)d.glyphSelection, 4, e.Seed);
        uint tick = (uint)Mathf.FloorToInt(age * d.jumpFrequency / modifiers.Lifetime);
        int jump = (int)(Hash(e.Seed ^ tick) % 3) - 1;
        float quantum = size * d.positionQuantization;
        position.x = Mathf.Round(position.x / quantum) * quantum + jump * quantum;
        position.y = Mathf.Round(position.y / quantum) * quantum;
        float disintegration = Mathf.Clamp01((age / e.Lifetime - .35f) * d.disintegrationRate);
        int width = PixelTrailVisualTemplates.Width(shape), height = PixelTrailVisualTemplates.Height(shape);
        for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
        {
            if (!PixelTrailVisualTemplates.Contains(shape, x, y)) continue;
            uint seed = Hash(e.Seed + (uint)(x + y * 31));
            Vector2 point = position + new Vector2(x - (width - 1) * .5f, (height - 1) * .5f - y) * size;
            if (Unit(seed) < disintegration)
            {
                float fall = disintegration - Unit(seed);
                if (fall > .3f) continue;
                point += new Vector2(((seed & 1) == 0 ? -1 : 1) * Mathf.Ceil(fall * 8) * modifiers.Width, -Mathf.Ceil(fall * 12)) * size;
            }
            r.AddVisualPixel(point, size, r.VisualPaletteIndex(age / e.Lifetime) + (shape > 1 ? 3 : -2));
        }
    }
    private void DrawGlitch(PixelTrailRenderer r, Element e, Vector2 position, float age)
    {
        var g = settings.glitch; float size = PixelSize;
        int sign = (e.Seed & 1) == 0 ? -1 : 1;
        float shift = g.horizontalDisplacement * size * modifiers.Width * sign;
        position.x += shift;
        int color = r.VisualPaletteIndex(age / e.Lifetime) - 3;
        bool copy = Unit(Hash(e.Seed)) < g.duplicateProbability;
        for (int y = 0; y < g.fragmentSize.y; y++) for (int x = 0; x < g.fragmentSize.x; x++)
        {
            Vector2 point = position + new Vector2(x - g.fragmentSize.x * .5f, y) * size;
            r.AddVisualPixel(point, size, color + (y & 1) * 3);
            if (copy) r.AddVisualPixel(point - Vector2.right * shift * 2, size, color + 5);
        }
    }
    private void DrawGhost(PixelTrailRenderer r, Element e, Vector2 position, float age)
    {
        var g = settings.ghost;
        float sideSign = (e.Seed & 1) == 0 ? -1 : 1;
        float phase = Unit(e.Seed) * Mathf.PI * 2;
        float drift = sideSign * age * g.driftStrength + Mathf.Sin(phase + age * 4 / modifiers.Lifetime) * g.driftStrength * .15f;
        position += Vector2.Perpendicular(e.Direction) * (drift * modifiers.ParticleSpeed * modifiers.Width);
        int frame = Mathf.FloorToInt(age * g.animationSpeed / modifiers.Lifetime) & 1;
        float dissolve = Mathf.Clamp01((age - e.Lifetime + g.dissolveDuration * modifiers.Lifetime) / (g.dissolveDuration * modifiers.Lifetime));
        DrawMask(r, 7 + frame, position, PixelSize * g.ghostSize, 0, 1, r.VisualPaletteIndex(age / e.Lifetime) - 2, e.Seed, dissolve, 210, false);
    }
    private static void DrawMask(PixelTrailRenderer r, int shape, Vector2 position, float size, float sin, float cos,
        int color, uint seed, float dissolve, byte alpha, bool facets)
    {
        int width = PixelTrailVisualTemplates.Width(shape), height = PixelTrailVisualTemplates.Height(shape);
        for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
        {
            if (!PixelTrailVisualTemplates.Contains(shape, x, y)) continue;
            if (Unit(Hash(seed + (uint)(x + y * 31))) < dissolve) continue;
            float dx = x - (width - 1) * .5f, dy = (height - 1) * .5f - y;
            Vector2 point = position + new Vector2(dx * cos - dy * sin, dx * sin + dy * cos) * size;
            bool edge = x == 0 || x == width - 1 || y == 0 || y == height - 1;
            int index = facets ? (x < width / 2 ? color - 3 : Mathf.Max(9, color + 5))
                : edge ? Mathf.Max(10, color + 7) : color;
            r.AddVisualPixel(point, size, index, alpha);
        }
    }
}

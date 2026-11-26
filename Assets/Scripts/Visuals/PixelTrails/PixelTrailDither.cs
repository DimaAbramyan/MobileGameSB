using UnityEngine;

/// <summary>Ordered world-cell thresholds. Signed coordinates tile identically across the origin.</summary>
public static class PixelTrailDither
{
    public static float BayerThreshold(Vector2Int grid, bool eight)
    {
        int value = 0, bits = eight ? 3 : 2;
        for (int bit = 0; bit < bits; bit++)
        {
            int x = (grid.x >> bit) & 1, y = (grid.y >> bit) & 1;
            value = value * 4 + ((x ^ y) << 1) + y;
        }
        return (value + .5f) / (eight ? 64f : 16f);
    }
}

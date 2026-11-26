using System;
using UnityEngine;

public enum DirectedWaveWingBendFalloff
{
    Smooth,
    Linear
}

[Serializable]
public struct DirectedWaveWingBendSettings
{
    public bool enabled;
    public float leftAngle;
    [Range(0f, 1f)] public float leftInnerBoundary;
    public float rightAngle;
    [Range(0f, 1f)] public float rightInnerBoundary;
    public DirectedWaveWingBendFalloff falloff;
}

/// <summary>Position-only deformation, shared by the runtime solver and scene editing.</summary>
public readonly struct DirectedWaveWingBend
{
    private readonly DirectedWaveWingBendSettings settings;
    private readonly Vector3 center;
    private readonly float leftExtent;
    private readonly float rightExtent;
    private readonly bool vertical;

    public static bool Supports(DirectedWaveFormationLayout layout) => layout is
        DirectedWaveFormationLayout.HorizontalLine or DirectedWaveFormationLayout.VerticalLine
        or DirectedWaveFormationLayout.Grid or DirectedWaveFormationLayout.CustomPoints
        or DirectedWaveFormationLayout.Arc or DirectedWaveFormationLayout.VShape;

    public DirectedWaveWingBend(in DirectedWaveWingBendSettings settings,
        DirectedWaveFormationLayout layout, Vector3 center, Bounds bounds)
    {
        this.settings = Supports(layout) ? settings : default;
        this.center = center;
        // Custom Grid is stored as CustomPoints. A single column has no X wing,
        // so it uses Y like VerticalLine. Indices never determine the side.
        vertical = layout == DirectedWaveFormationLayout.VerticalLine
            || ((layout == DirectedWaveFormationLayout.Grid
                    || layout == DirectedWaveFormationLayout.CustomPoints)
                && bounds.size.x <= 0.00001f && bounds.size.y > 0.00001f);
        float origin = vertical ? center.y : center.x;
        leftExtent = Mathf.Max(0f, origin - (vertical ? bounds.min.y : bounds.min.x));
        rightExtent = Mathf.Max(0f, (vertical ? bounds.max.y : bounds.max.x) - origin);
    }

    public Vector3 Apply(Vector3 position)
    {
        if (!settings.enabled)
            return position;

        Vector3 delta = position - center;
        float along = vertical ? delta.y : delta.x;
        if (Mathf.Abs(along) <= 0.00001f)
            return position;

        bool left = along < 0f;
        float angle = left ? settings.leftAngle : settings.rightAngle;
        float extent = left ? leftExtent : rightExtent;
        if (angle == 0f || !float.IsFinite(angle) || extent <= 0.00001f)
            return position;

        float boundary = Mathf.Clamp01(left ? settings.leftInnerBoundary : settings.rightInnerBoundary);
        float distance = Mathf.Clamp01(Mathf.Abs(along) / extent);
        // At one, only the geometrical edge has influence; avoid division by zero.
        float influence = boundary >= 1f ? (distance >= 1f ? 1f : 0f)
            : Mathf.Clamp01((distance - boundary) / (1f - boundary));
        if (influence <= 0f)
            return position;
        if (settings.falloff == DirectedWaveWingBendFalloff.Smooth)
            influence = influence * influence * (3f - 2f * influence);

        // Opposite signs make identical settings mirror across the wing axis.
        float radians = angle * influence * (left ? -1f : 1f) * Mathf.Deg2Rad;
        float sin = Mathf.Sin(radians);
        float cos = Mathf.Cos(radians);
        return center + new Vector3(delta.x * cos - delta.y * sin,
            delta.x * sin + delta.y * cos, delta.z);
    }
}

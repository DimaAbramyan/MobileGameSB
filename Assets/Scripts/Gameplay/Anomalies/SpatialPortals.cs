using System;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

[Serializable]
public sealed class SpatialPortalsSettings
{
    [Range(.1f, 4f)] public float radius = .65f;
    [Tooltip("Minimum and maximum lifetime in seconds.")]
    public Vector2 lifetime = new(15f, 20f);
    [Tooltip("Minimum center-to-center distance in world units.")]
    [Range(0f, 30f)] public float minimumDistance = 3f;
    [Range(0f, 5f)] public float boundaryPadding = .2f;
    [Range(1, 12)] public int maximumLaserPasses = 4;

    internal bool IsValid => BattleAnomalySettings.InRange(radius, .1f, 4f)
        && BattleAnomalySettings.Range(lifetime, .25f, 120f)
        && BattleAnomalySettings.InRange(minimumDistance, 0f, 30f)
        && BattleAnomalySettings.InRange(boundaryPadding, 0f, 5f)
        && maximumLaserPasses is >= 1 and <= 12;
}

// Published once per pair to the battle or isolated Preview World.
[Serializable]
public struct SpatialPortalPair : IComponentData
{
    public float2 First, Second;
    public float Radius;
    public int MaximumLaserPasses, Generation;
    public bool IsActive => Radius > 0f;

    public static bool TryCreate(Rect bounds, SpatialPortalsSettings settings, int seed, int generation,
        in SpatialPortalPair previous, out SpatialPortalPair pair)
    {
        pair = default;
        float padding = settings.radius + settings.boundaryPadding;
        float2 min = new(bounds.xMin + padding, bounds.yMin + padding);
        float2 max = new(bounds.xMax - padding, bounds.yMax - padding);
        float separation = math.max(settings.minimumDistance, settings.radius * 2f + .002f);
        if (math.any(max < min) || math.distancesq(min, max) < separation * separation) return false;

        int rolls = 0;
        int pairSeed = unchecked(seed ^ (generation * 0x45d9f3b));
        float2 first = default, second = default;
        float minimumSquared = separation * separation;
        bool found = false;
        for (int i = 0; i < 24; i++)
        {
            first = Sample(min, max, pairSeed, ref rolls);
            second = Sample(min, max, pairSeed, ref rolls);
            if (math.distancesq(first, second) < minimumSquared
                || !IsNewLocation(first, previous) || !IsNewLocation(second, previous)) continue;
            found = true;
            break;
        }

        if (!found)
        {
            // The two diagonals remain usable when the minimum distance is near the arena diagonal.
            bool flip = BattleAnomalyRandom.Unit(pairSeed, ref rolls) < .5f;
            first = new float2(min.x, flip ? min.y : max.y);
            second = new float2(max.x, flip ? max.y : min.y);
            if (!IsNewLocation(first, previous) || !IsNewLocation(second, previous))
            {
                first.y = flip ? max.y : min.y;
                second.y = flip ? min.y : max.y;
            }
            if (!IsNewLocation(first, previous) || !IsNewLocation(second, previous)) return false;
        }
        pair = new SpatialPortalPair
        {
            First = first, Second = second, Radius = settings.radius,
            Generation = generation, MaximumLaserPasses = settings.maximumLaserPasses
        };
        return true;
    }

    private static bool IsNewLocation(float2 point, in SpatialPortalPair previous) => previous.Generation == 0
        || math.distancesq(point, previous.First) > .000001f && math.distancesq(point, previous.Second) > .000001f;

    private static float2 Sample(float2 min, float2 max, int seed, ref int rolls) =>
        math.lerp(min, max, new float2(BattleAnomalyRandom.Unit(seed, ref rolls),
            BattleAnomalyRandom.Unit(seed, ref rolls)));

    public bool Fits(Rect bounds, float padding)
    {
        float2 min = new(bounds.xMin + Radius + padding, bounds.yMin + Radius + padding);
        float2 max = new(bounds.xMax - Radius - padding, bounds.yMax - Radius - padding);
        const float tolerance = .00001f;
        return math.all(First >= min - tolerance) && math.all(First <= max + tolerance)
            && math.all(Second >= min - tolerance) && math.all(Second <= max + tolerance);
    }
}

public struct SpatialPortalEntrySweep
{
    public float2 Start, End;
    public float Fraction;
    public bool Exists;
}

public static class SpatialPortalGeometry
{
    private const float ExitClearance = .0001f;

    public static bool HasTrail(Component projectile) =>
        projectile != null && projectile.GetComponentInChildren<TrailRenderer>(true) != null;

    public static bool TryMoveTransform(in SpatialPortalPair pair, Vector3 from, Vector3 to,
        out Vector3 destination)
    {
        bool moved = TryMove(pair, new float2(from.x, from.y), new float2(to.x, to.y),
            out _, out _, out _, out float2 point);
        destination = new Vector3(point.x, point.y, to.z);
        return moved;
    }

    // Both directions use the same sweep. The opposite rim preserves the lateral
    // offset and puts the shot outside the destination, facing away from it.
    public static bool TryTransit(in SpatialPortalPair pair, float2 from, float2 travel,
        out float fraction, out float2 exit)
    {
        fraction = float.PositiveInfinity;
        exit = default;
        if (!pair.IsActive) return false;
        float lengthSquared = math.lengthsq(travel);
        if (lengthSquared <= 1e-12f) return false;
        float radiusSquared = pair.Radius * pair.Radius;
        float a = EntryFraction(from - pair.First, travel, lengthSquared, radiusSquared);
        float b = EntryFraction(from - pair.Second, travel, lengthSquared, radiusSquared);
        fraction = math.min(a, b);
        if (!math.isfinite(fraction)) return false;

        float2 entryCenter = a <= b ? pair.First : pair.Second;
        float2 exitCenter = a <= b ? pair.Second : pair.First;
        float2 direction = travel * math.rsqrt(lengthSquared);
        float2 offset = from + travel * fraction - entryCenter;
        exit = exitCenter + offset - direction * (2f * math.dot(offset, direction) - ExitClearance);
        return true;
    }

    public static bool TryMove(in SpatialPortalPair pair, float2 from, float2 to,
        out float fraction, out float2 entry, out float2 exit, out float2 destination)
    {
        float2 travel = to - from;
        bool moved = TryTransit(pair, from, travel, out fraction, out exit);
        entry = moved ? from + travel * fraction : to;
        destination = moved ? exit + travel * (1f - fraction) : to;
        return moved;
    }

    private static float EntryFraction(float2 offset, float2 travel, float lengthSquared, float radiusSquared)
    {
        float depth = math.lengthsq(offset) - radiusSquared;
        float approach = math.dot(offset, travel);
        // A shot born inside a portal must leave before it can enter.
        if (depth < 0f || approach >= 0f) return float.PositiveInfinity;
        float closest = math.min(-approach / lengthSquared, 1f);
        if (math.lengthsq(offset + travel * closest) > radiusSquared) return float.PositiveInfinity;
        // This form avoids cancellation on long sweeps across a small portal.
        float2 unit = travel * math.rsqrt(lengthSquared);
        float perpendicular = offset.x * unit.y - offset.y * unit.x;
        float along = math.sqrt(math.max(0f, radiusSquared - perpendicular * perpendicular));
        return math.clamp((-math.dot(offset, unit) - along) * math.rsqrt(lengthSquared), 0f, 1f);
    }
}

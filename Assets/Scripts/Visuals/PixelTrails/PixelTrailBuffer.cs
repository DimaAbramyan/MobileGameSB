using System.Collections.Generic;
using UnityEngine;

/// <summary>Dense, bounded particles with O(1) insertion/removal and an intrusive eviction queue.</summary>
public sealed class PixelTrailBuffer
{
    public struct Cell
    {
        public Vector2Int Grid;
        public int Owner;
        public float Born;
        public Vector2 Position;
        public Vector2 InitialPosition;
        public Vector2 DirectionalVelocity;
        public Vector2 Velocity;
        public Vector2 NoisePhase;
        public bool Moving;
        public bool Indexed;
        public Vector2 WidthAxis;
        public float DensityThreshold;
        public Vector2 BreakupVelocity;
        public float BreakupStartAge;
        public float DitherThreshold;
    }

    private readonly Cell[] cells;
    private readonly Dictionary<(int, Vector2Int), int> indices;
    private readonly int[] next, previous;
    private int head = -1, tail = -1;
    private PixelTrailProfile profile;
    private PixelTrailModifiers modifiers = PixelTrailModifiers.Identity;
    public float Lifetime { get; private set; }
    public float ParticleSizeMultiplier => modifiers.ParticleSize;
    public float WidthMultiplier => modifiers.Width;
    public int Capacity => cells.Length;
    public PixelTrailVisualBuffer Visuals { get; private set; }
    public bool HasLiveVisuals => Visuals != null && Visuals.Count > 0;
    private readonly float[] speedIntegral = new float[65];
    private readonly float[] halfWidths = new float[65];
    private readonly float[] densities = new float[65];
    private readonly float[] fadeVisibility = new float[65];
    private Vector2 fieldPhase;
    private Vector2 birthDirection, birthVelocity;
    private bool overrideSpawnWidth;
    private float spawnHalfWidth;
    private uint sequence;
    public int Count { get; private set; }
    public long TotalEmitted { get; private set; }
    public Cell this[int index] => cells[index];

    public PixelTrailBuffer(int capacity)
    {
        cells = new Cell[capacity];
        indices = new Dictionary<(int, Vector2Int), int>(capacity);
        next = new int[capacity];
        previous = new int[capacity];
    }

    public void ConfigureMotion(PixelTrailProfile settings)
        => ConfigureMotionWithModifiers(settings, PixelTrailModifiers.Identity);

    public void ConfigureMotionWithModifiers(PixelTrailProfile settings, PixelTrailModifiers settingsModifiers)
    {
        profile = settings;
        modifiers = settingsModifiers;
        Lifetime = profile.lifetime * modifiers.Lifetime;
        overrideSpawnWidth = profile.overrideEmissionSpawnWidth;
        spawnHalfWidth = profile.emissionSpawnWidth * modifiers.Width * .5f;
        Visuals = profile.composition != null && profile.composition.effect != PixelTrailVisualEffect.None
            ? new PixelTrailVisualBuffer(profile, modifiers) : null;
        for (int i = 0; i < 65; i++)
        {
            float t = i / 64f;
            float width = profile.widthMode == PixelTrailWidthMode.OverLifetime
                ? profile.width * profile.widthOverLifetime.Evaluate(t) : profile.width;
            width = Mathf.Max(1f, Mathf.Clamp(width, 1f, profile.maxWidth) * modifiers.Width);
            halfWidths[i] = (width - 1f) * .5f * profile.cellSize;
            densities[i] = profile.emissionDensity * (profile.densityMode == PixelTrailDensityMode.OverLifetime
                ? Mathf.Clamp01(profile.densityOverLifetime.Evaluate(t)) : 1f);
            fadeVisibility[i] = profile.fadeMode == PixelTrailFadeMode.Legacy ? 1f
                : 1f - Mathf.Clamp01(profile.fadeOverLifetime.Evaluate(t));
        }
        uint noise = Hash(unchecked((uint)profile.noiseSeed));
        fieldPhase = new Vector2(Unit(noise), Unit(Hash(noise))) * (Mathf.PI * 2);
        speedIntegral[0] = 0f;
        for (int i = 1; i < speedIntegral.Length; i++)
            speedIntegral[i] = speedIntegral[i - 1] +
                (profile.speedOverLifetime.Evaluate((i - 1) / 64f) + profile.speedOverLifetime.Evaluate(i / 64f)) / 128f;
    }

    public void BeginEmission(Vector2 worldDirection, Vector2 emitterVelocity)
    {
        birthDirection = worldDirection.normalized;
        birthVelocity = emitterVelocity;
    }

    public static Vector2Int ToGrid(Vector2 position, float size) => new Vector2Int(
        Mathf.FloorToInt(position.x / size), Mathf.FloorToInt(position.y / size));

    public void Stamp(Vector2Int grid, int owner, float born)
        => StampCore(grid, owner, born, Vector2.zero);

    private void StampCore(Vector2Int grid, int owner, float born, Vector2 breakupAxis)
    {
        bool moving = profile != null && profile.HasParticleMotion;
        var key = (owner, grid);
        if (!moving && indices.TryGetValue(key, out int slot))
        {
            cells[slot].Born = Mathf.Max(cells[slot].Born, born);
            Unlink(slot);
            Append(slot);
            return;
        }
        uint id = ++sequence;
        Vector2 position = profile != null ? ((Vector2)grid + Vector2.one * .5f) * profile.cellSize : Vector2.zero;
        AddParticle(grid, position, Vector2.zero, breakupAxis, owner, born, moving, !moving, id);
    }

    public void EmitParticle(Vector2 center, Vector2 transverse, int owner, float born, uint id)
    {
        float uniform = Unit(Hash(unchecked((uint)profile.randomSeed) ^ id));
        float offset = DistributionOffset(profile.widthDistribution, uniform);
        Vector2 axis = transverse.normalized * offset;
        Vector2 position;
        if (overrideSpawnWidth)
        {
            Vector2 birthAxis = birthDirection.sqrMagnitude > .000001f
                ? Vector2.Perpendicular(birthDirection) : transverse.normalized;
            position = center + birthAxis * ((uniform * 2f - 1f) * spawnHalfWidth);
        }
        else position = center + axis * halfWidths[0];
        AddParticle(ToGrid(position, profile.cellSize), position, axis, axis, owner, born, true, false, id);
    }

    public static float DistributionOffset(PixelTrailWidthDistribution distribution, float uniform)
    {
        float value = uniform * 2f - 1f;
        if (distribution == PixelTrailWidthDistribution.CenterWeighted) return Mathf.Sign(value) * value * value;
        if (distribution == PixelTrailWidthDistribution.EdgeWeighted) return Mathf.Sign(value) * Mathf.Sqrt(Mathf.Abs(value));
        return value;
    }

    private void AddParticle(Vector2Int grid, Vector2 position, Vector2 axis, Vector2 breakupAxis, int owner, float born,
        bool moving, bool indexed, uint id)
    {
        if (Count == cells.Length) RemoveAt(head);
        int index = Count++;
        TotalEmitted++;
        var cell = new Cell { Grid = grid, Owner = owner, Born = born, Moving = moving, Indexed = indexed,
            InitialPosition = position, Position = position, WidthAxis = axis,
            DitherThreshold = Unit(Hash(unchecked((uint)(profile != null ? profile.ditherSeed : 0)) ^ id)),
            DensityThreshold = Unit(Hash(unchecked((uint)(profile != null ? profile.densitySeed : 0)) ^ id)) };
        if (moving)
        {
            if (profile.breakupEnabled)
            {
                uint breakup = Hash(unchecked((uint)profile.breakupSeed) ^ id);
                float angle = Unit(breakup) * Mathf.PI * 2;
                Vector2 outward = breakupAxis.sqrMagnitude > .000001f ? breakupAxis.normalized
                    : Vector2.Perpendicular(birthDirection == Vector2.zero ? Vector2.down : birthDirection) * (Unit(breakup) < .5f ? -1 : 1);
                Vector2 direction = profile.breakupDirection == PixelTrailBreakupDirection.Outward ? outward
                    : profile.breakupDirection == PixelTrailBreakupDirection.Directional ? profile.breakupVector.normalized
                    : new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                cell.BreakupVelocity = direction * (Mathf.Lerp(profile.breakupSpeedMin, profile.breakupSpeedMax, Unit(Hash(breakup))) * profile.breakupStrength * modifiers.ParticleSpeed);
                cell.BreakupStartAge = profile.breakupStart * (1 - profile.breakupEdgeBias * Mathf.Clamp01(breakupAxis.magnitude)) * Lifetime;
            }
            var mode = profile.motionMode;
            if ((mode & PixelTrailMotionMode.Directional) != 0)
                cell.DirectionalVelocity = birthDirection * (profile.speed * modifiers.ParticleSpeed);
            if ((mode & PixelTrailMotionMode.VelocityInheritance) != 0)
                cell.Velocity = birthVelocity * (profile.inheritVelocityFactor * modifiers.ParticleSpeed);
            uint seed = Hash(unchecked((uint)profile.randomSeed) ^ id);
            if ((mode & PixelTrailMotionMode.RandomDrift) != 0)
            {
                float angle = Unit(seed) * Mathf.PI * 2f;
                float speed = Mathf.Lerp(profile.randomSpeedMin, profile.randomSpeedMax, Unit(Hash(seed)));
                cell.Velocity += new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (speed * modifiers.ParticleSpeed);
            }
            float spatial = profile.turbulenceFrequency * Mathf.PI * 2f;
            cell.NoisePhase = cell.InitialPosition * spatial +
                new Vector2(Unit(Hash(seed + 1)), Unit(Hash(seed + 2))) * (Mathf.PI * 2f);
        }
        if (indexed) indices.Add((owner, grid), index);
        cells[index] = cell;
        Append(index);
        Visuals?.OnPrimaryBirth(cell, birthDirection, id);
    }

    // Includes both endpoints. Teleports are rejected by the emitter before this traversal.
    public void Segment(Vector2Int from, Vector2Int to, int owner, float startTime, float endTime,
        int width, bool horizontalWidth)
    {
        int dx = Mathf.Abs(to.x - from.x), dy = Mathf.Abs(to.y - from.y);
        int sx = from.x < to.x ? 1 : -1, sy = from.y < to.y ? 1 : -1;
        int error = dx - dy, steps = Mathf.Max(dx, dy), step = 0;
        while (true)
        {
            float born = Mathf.Lerp(startTime, endTime, steps == 0 ? 1f : (float)step / steps);
            for (int w = 0; w < width; w++)
            {
                int offset = w - width / 2;
                Vector2 edge = (horizontalWidth ? Vector2.right : Vector2.up) * (offset / (float)Mathf.Max(1, width / 2));
                StampCore(from + (horizontalWidth ? new Vector2Int(offset, 0) : new Vector2Int(0, offset)), owner, born, edge);
            }
            if (from == to) break;
            int twice = error * 2;
            if (twice > -dy) { error -= dy; from.x += sx; }
            if (twice < dx) { error += dx; from.y += sy; }
            step++;
        }
    }

    /// <summary>Evaluate from birth, not last frame: no rounding drift or frame-rate-dependent integration.</summary>
    public void UpdateMotion(float now)
    {
        if (profile == null) return;
        bool turbulence = (profile.motionMode & PixelTrailMotionMode.Turbulence) != 0;
        float omega = profile.turbulenceSpeed * Mathf.PI * 2f;
        for (int i = 0; i < Count; i++)
        {
            ref Cell cell = ref cells[i];
            if (!cell.Moving) continue;
            float age = Mathf.Clamp(now - cell.Born, 0f, Lifetime);
            float sample = age / Lifetime * 64f;
            int lower = Mathf.Min((int)sample, 63);
            float distance = Mathf.Lerp(speedIntegral[lower], speedIntegral[lower + 1], sample - lower) * Lifetime;
            Vector2 position = cell.InitialPosition + cell.DirectionalVelocity * distance + cell.Velocity * age;
            position += cell.WidthAxis * (SampleTable(halfWidths, sample) - halfWidths[0]);
            if (turbulence)
            {
                Vector2 phase = cell.NoisePhase;
                Vector2 offset = omega > .0001f
                    ? new Vector2(Mathf.Cos(phase.x) - Mathf.Cos(phase.x + omega * age),
                        Mathf.Cos(phase.y) - Mathf.Cos(phase.y + omega * age)) / omega
                    : new Vector2(Mathf.Sin(phase.x), Mathf.Sin(phase.y)) * age;
                position += offset * (profile.turbulenceStrength * modifiers.ParticleSpeed);
            }
            if (profile.breakupEnabled)
                position += cell.BreakupVelocity * BreakupDistance(age - cell.BreakupStartAge, profile.breakupDuration * Lifetime);
            if (profile.spatialNoiseEnabled)
            {
                float frequency = profile.noiseScale * Mathf.PI * 2;
                float evolution = profile.noiseEvolutionSpeed * Mathf.PI * 2;
                Vector2 phase = new Vector2(cell.InitialPosition.y, cell.InitialPosition.x) * frequency + fieldPhase;
                position += new Vector2(FieldIntegral(phase.x, evolution, cell.Born, age),
                    FieldIntegral(phase.y, -evolution, cell.Born, age)) * (profile.noiseStrength * modifiers.ParticleSpeed);
            }
            cell.Position = position;
            cell.Grid = ToGrid(position, profile.cellSize);
        }
    }

    public bool IsVisible(int index, float now)
    {
        if (profile == null) return true;
        float sample = Mathf.Clamp01((now - cells[index].Born) / Lifetime) * 64f;
        if (cells[index].DensityThreshold >= SampleTable(densities, sample)) return false;
        if (profile.fadeMode == PixelTrailFadeMode.Legacy) return true;
        float t = sample / 64f;
        if (t >= profile.fadeEnd) return false;
        if (t < profile.fadeStart) return true;
        float fade = (t - profile.fadeStart) / Mathf.Max(.000001f, profile.fadeEnd - profile.fadeStart);
        float threshold = profile.fadeMode == PixelTrailFadeMode.RandomDither ? cells[index].DitherThreshold
            : PixelTrailDither.BayerThreshold(cells[index].Grid, profile.fadeMode == PixelTrailFadeMode.Bayer8x8);
        return threshold < SampleTable(fadeVisibility, fade * 64f);
    }

    // Integral of smoothstep velocity ramp. Position and velocity are continuous at both boundaries.
    private static float BreakupDistance(float elapsed, float duration)
    {
        if (elapsed <= 0) return 0;
        if (elapsed >= duration) return elapsed - duration * .5f;
        float u = elapsed / duration;
        return duration * u * u * u * (1 - .5f * u);
    }

    private static float FieldIntegral(float phase, float omega, float born, float age)
        => Mathf.Abs(omega) > .0001f ? (Mathf.Cos(phase + omega * born) - Mathf.Cos(phase + omega * (born + age))) / omega
            : Mathf.Sin(phase) * age;

    private static float SampleTable(float[] table, float sample)
    {
        int lower = Mathf.Min((int)sample, 63);
        return Mathf.Lerp(table[lower], table[lower + 1], sample - lower);
    }

    public void Expire(float now, float lifetime)
    {
        Visuals?.Expire(now);
        for (int i = Count - 1; i >= 0; i--)
            if (now - cells[i].Born >= lifetime) RemoveAt(i);
    }

    public void ClearOwner(int owner)
    {
        Visuals?.ClearOwner(owner);
        for (int i = Count - 1; i >= 0; i--)
            if (cells[i].Owner == owner) RemoveAt(i);
    }

    public void Clear() { Visuals?.Clear(); Count = 0; indices.Clear(); head = tail = -1; sequence = 0; }

    private void Append(int index)
    {
        previous[index] = tail;
        next[index] = -1;
        if (tail >= 0) next[tail] = index;
        else head = index;
        tail = index;
    }

    private void Unlink(int index)
    {
        int before = previous[index], after = next[index];
        if (before >= 0) next[before] = after;
        else head = after;
        if (after >= 0) previous[after] = before;
        else tail = before;
    }

    private void RemoveAt(int index)
    {
        if (cells[index].Indexed) indices.Remove((cells[index].Owner, cells[index].Grid));
        Unlink(index);
        Count--;
        if (index == Count) return;
        cells[index] = cells[Count];
        previous[index] = previous[Count];
        next[index] = next[Count];
        if (previous[index] >= 0) next[previous[index]] = index;
        else head = index;
        if (next[index] >= 0) previous[next[index]] = index;
        else tail = index;
        if (cells[index].Indexed) indices[(cells[index].Owner, cells[index].Grid)] = index;
    }

    private static uint Hash(uint value)
    {
        unchecked { value ^= value >> 16; value *= 0x7feb352du; value ^= value >> 15; value *= 0x846ca68bu; return value ^ (value >> 16); }
    }
    private static float Unit(uint value) => (value & 0xffffffu) / 16777216f;
}

using UnityEngine;
using System.Collections.Generic;

/// <summary>Fixed ring of analytic visual elements. Births only originate from primary particles, never from other elements.</summary>
public sealed partial class PixelTrailVisualBuffer
{
    private struct Element
    {
        public bool Active;
        public int Owner;
        public uint Seed;
        public float Born, Lifetime;
        public Vector2 Origin, Velocity, DirectionalVelocity, Direction;
    }
    private readonly Element[] elements;
    private readonly PixelTrailProfile profile;
    private readonly PixelTrailCompositionSettings settings;
    private readonly PixelTrailModifiers modifiers;
    private readonly float[] speedIntegral = new float[65];
    private int cursor, birthBudget;
    private readonly Dictionary<int, double> sourceCredits = new(16);
    public int Count { get; private set; }
    public int Capacity => elements.Length;
    public long TotalBorn { get; private set; }
    public long EvictedElements { get; private set; }
    public int DroppedBirthsLastFrame { get; private set; }
    public PixelTrailVisualEffect Effect => settings.effect;
    public int QuadBudget => settings.maxVisualQuads;

    public PixelTrailVisualBuffer(PixelTrailProfile profile, PixelTrailModifiers modifiers)
    {
        this.profile = profile; this.modifiers = modifiers; settings = profile.composition;
        elements = new Element[settings.maxActiveElements]; birthBudget = settings.maxBirthsPerFrame;
        for (int i = 1; i < speedIntegral.Length; i++)
            speedIntegral[i] = speedIntegral[i - 1] +
                (profile.speedOverLifetime.Evaluate((i - 1) / 64f) + profile.speedOverLifetime.Evaluate(i / 64f)) / 128f;
    }
    public void BeginFrame() { birthBudget = settings.maxBirthsPerFrame; DroppedBirthsLastFrame = 0; }
    public void RegisterSource(int owner)
    {
        if (!sourceCredits.ContainsKey(owner)) sourceCredits.Add(owner, 0);
    }
    public void UnregisterSource(int owner) => sourceCredits.Remove(owner);
    public void OnPrimaryBirth(PixelTrailBuffer.Cell cell, Vector2 direction, uint birthId)
    {
        float rate;
        float lifetime;
        switch (settings.effect)
        {
            case PixelTrailVisualEffect.Electric: rate = settings.electric.arcFrequency; lifetime = settings.electric.arcLifetime; break;
            case PixelTrailVisualEffect.Crystal: rate = settings.crystal.fragmentRate; lifetime = settings.crystal.breakupDelay + settings.crystal.secondaryLifetime; break;
            case PixelTrailVisualEffect.Digital: rate = settings.digital.symbolFrequency; lifetime = settings.digital.symbolLifetime; break;
            case PixelTrailVisualEffect.Glitch: rate = settings.glitch.glitchFrequency; lifetime = settings.glitch.distortionDuration; break;
            case PixelTrailVisualEffect.Ghost: rate = settings.ghost.ghostSpawnRate; lifetime = settings.ghost.ghostLifetime; break;
            default: return;
        }
        uint seed = Hash(birthId ^ unchecked((uint)settings.seed));
        double ratio = rate / (double)Mathf.Max(.001f, profile.emissionRate);
        sourceCredits.TryGetValue(cell.Owner, out double carry);
        carry += ratio;
        int births = (int)System.Math.Floor(carry + 1e-9);
        sourceCredits[cell.Owner] = System.Math.Max(0, carry - births);
        int allowed = Mathf.Min(births, birthBudget);
        DroppedBirthsLastFrame = (int)System.Math.Min(int.MaxValue, (long)DroppedBirthsLastFrame + births - allowed);
        birthBudget -= allowed;
        for (int i = 0; i < allowed; i++)
        {
            uint variation = Hash(seed + (uint)i + 1);
            if (elements[cursor].Active) EvictedElements++; else Count++;
            elements[cursor] = new Element { Active = true, Owner = cell.Owner, Seed = variation, Born = cell.Born,
                Lifetime = lifetime * modifiers.Lifetime, Origin = cell.Position,
                Direction = direction.sqrMagnitude > .000001f ? direction.normalized : Vector2.down,
                DirectionalVelocity = cell.DirectionalVelocity, Velocity = cell.Velocity };
            cursor = (cursor + 1) % elements.Length; TotalBorn++;
        }
    }
    public void Expire(float now)
    {
        for (int i = 0; i < elements.Length; i++)
            if (elements[i].Active && now - elements[i].Born >= elements[i].Lifetime) { elements[i].Active = false; Count--; }
    }
    public void ClearOwner(int owner)
    {
        sourceCredits.Remove(owner);
        for (int i = 0; i < elements.Length; i++)
            if (elements[i].Active && elements[i].Owner == owner) { elements[i].Active = false; Count--; }
    }
    public void Clear()
    {
        System.Array.Clear(elements, 0, elements.Length); sourceCredits.Clear(); Count = cursor = 0; BeginFrame();
    }
    public void Draw(PixelTrailRenderer renderer, float now)
    {
        // Newer elements remain visible when the shared quad budget is saturated.
        for (int offset = 1; offset <= elements.Length && renderer.RemainingVisualQuads > 0; offset++)
        {
            ref Element e = ref elements[(cursor - offset + elements.Length) % elements.Length];
            if (!e.Active) continue;
            float age = now - e.Born;
            if (age < 0 || age >= e.Lifetime) continue;
            float sample = Mathf.Clamp01(age / e.Lifetime) * 64;
            int lower = Mathf.Min((int)sample, 63);
            float distance = Mathf.Lerp(speedIntegral[lower], speedIntegral[lower + 1], sample - lower) * e.Lifetime;
            Vector2 position = e.Origin + e.DirectionalVelocity * distance + e.Velocity * age;
            switch (settings.effect)
            {
                case PixelTrailVisualEffect.Electric: DrawArc(renderer, e, position, age); break;
                case PixelTrailVisualEffect.Crystal: DrawCrystal(renderer, e, position, age); break;
                case PixelTrailVisualEffect.Digital: DrawDigital(renderer, e, position, age); break;
                case PixelTrailVisualEffect.Glitch: DrawGlitch(renderer, e, position, age); break;
                case PixelTrailVisualEffect.Ghost: DrawGhost(renderer, e, position, age); break;
            }
        }
    }
    public bool DistortPixel(Vector2Int original, float now, out Vector2Int shifted, out Vector2Int duplicate, out bool copy)
    {
        shifted = duplicate = original; copy = false;
        if (settings.effect != PixelTrailVisualEffect.Glitch) return true;
        var g = settings.glitch;
        float scaled = now * g.glitchFrequency / modifiers.Lifetime;
        if (scaled - Mathf.Floor(scaled) >= Mathf.Min(1, g.distortionDuration * g.glitchFrequency)) return true;
        uint seed = Hash(unchecked((uint)(original.y / g.fragmentSize.y)) ^ (uint)Mathf.FloorToInt(scaled) ^ unchecked((uint)settings.seed));
        if (Unit(seed) > .7f) return true;
        if ((seed & 15) == 0) return false;
        int distance = Mathf.RoundToInt(g.horizontalDisplacement * modifiers.Width * (.35f + Unit(Hash(seed)) * .65f));
        int sign = (seed & 1) == 0 ? 1 : -1;
        shifted.x += distance * sign;
        duplicate.x -= distance * sign;
        copy = Unit(Hash(seed + 3)) < g.duplicateProbability;
        return true;
    }
    private static uint Hash(uint value)
    {
        unchecked { value ^= value >> 16; value *= 0x7feb352du; value ^= value >> 15; value *= 0x846ca68bu; return value ^ (value >> 16); }
    }
    private static float Unit(uint value) => (value & 0xffffffu) / 16777216f;
    private float PixelSize => profile.cellSize * modifiers.ParticleSize;
    private static int ChooseFlag(int flags, int count, uint seed)
    {
        int enabled = 0;
        for (int i = 0; i < count; i++) if ((flags & (1 << i)) != 0) enabled++;
        int chosen = (int)(seed % (uint)Mathf.Max(1, enabled));
        for (int i = 0; i < count; i++) if ((flags & (1 << i)) != 0 && chosen-- == 0) return i;
        return 0;
    }
}

using System;
using UnityEngine;

[Serializable]
public sealed class ShipPixelTrailGlobalSettings
{
    [Min(0f), Tooltip("Multiplies each mount's intensity and the profile's emission rate/density.")]
    public float baseIntensity = 1f;
    [Min(.01f), Tooltip("Size of rendered pixels. Grid spacing and emission rate stay unchanged.")]
    public float particleSizeMultiplier = 1f;
    [Min(0f), Tooltip("Multiplies particle motion velocities, including drift, breakup and noise.")]
    public float particleSpeedMultiplier = 1f;
    [Min(.01f)] public float particleLifetimeMultiplier = 1f;
    [Min(.01f), Tooltip("Multiplies the profile's width, including its width-over-lifetime shape.")]
    public float trailWidthMultiplier = 1f;

    public PixelTrailModifiers Modifiers => new(particleSizeMultiplier, particleSpeedMultiplier,
        particleLifetimeMultiplier, trailWidthMultiplier);
}

/// <summary>Immutable simulation/render settings. Intensity stays on the emitter and does not split a Mesh.</summary>
public readonly struct PixelTrailModifiers : IEquatable<PixelTrailModifiers>
{
    public readonly float ParticleSize;
    public readonly float ParticleSpeed;
    public readonly float Lifetime;
    public readonly float Width;
    public static PixelTrailModifiers Identity => new(1, 1, 1, 1);

    public PixelTrailModifiers(float particleSize, float particleSpeed, float lifetime, float width)
    {
        ParticleSize = Positive(particleSize);
        ParticleSpeed = NonNegative(particleSpeed);
        Lifetime = Positive(lifetime);
        Width = Positive(width);
    }

    public static float NonNegative(float value)
        => float.IsNaN(value) || float.IsInfinity(value) ? 0 : Mathf.Max(0, value);
    private static float Positive(float value)
        => float.IsNaN(value) || float.IsInfinity(value) ? 1 : Mathf.Max(.01f, value);

    public bool Equals(PixelTrailModifiers other) => ParticleSize == other.ParticleSize
        && ParticleSpeed == other.ParticleSpeed && Lifetime == other.Lifetime && Width == other.Width;
    public override bool Equals(object obj) => obj is PixelTrailModifiers other && Equals(other);
    public override int GetHashCode()
    {
        unchecked
        {
            int hash = ParticleSize.GetHashCode();
            hash = hash * 397 ^ ParticleSpeed.GetHashCode();
            hash = hash * 397 ^ Lifetime.GetHashCode();
            return hash * 397 ^ Width.GetHashCode();
        }
    }
}

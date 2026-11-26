using System;
using UnityEngine;

[Flags]
public enum PixelTrailMotionMode
{
    Static = 0,
    Directional = 1,
    VelocityInheritance = 2,
    RandomDrift = 4,
    Turbulence = 8
}

public enum PixelTrailDirectionSpace { World, EmitterLocal }
public enum PixelTrailEmissionMode { Legacy, Distance, Time, Hybrid }
public enum PixelTrailWidthMode { Constant, OverLifetime }
public enum PixelTrailDensityMode { Constant, OverLifetime }
public enum PixelTrailWidthDistribution { Uniform, CenterWeighted, EdgeWeighted }
public enum PixelTrailBreakupDirection { Outward, Random, Directional }
public enum PixelTrailFadeMode { Legacy, RandomDither, Bayer4x4, Bayer8x8 }
public enum PixelTrailColorMode { Legacy, PaletteIndexCurve }

[CreateAssetMenu(menuName = "Game Content/Pixel Trail Profile")]
public sealed class PixelTrailProfile : ScriptableObject
{
    [Header("Palette Source (Preset preserves existing assets)")]
    public PixelTrailPaletteMode paletteMode;
    public Color baseColor = new Color(1, .188f, .188f, 1);
    public PixelTrailPaletteSettings paletteGeneration = new PixelTrailPaletteSettings();
    [Min(0.001f)] public float cellSize = 0.035f;
    [Range(1, 15), InspectorName("Base Width (Cells)")] public int width = 3;
    [Min(0.01f)] public float lifetime = 0.6f;
    [Range(1, 16000)] public int maxActiveCells = 1500;
    [Min(0.001f)] public float teleportThreshold = 2f;
    [Tooltip("Youngest to oldest. Alpha is also discrete; no RGB interpolation.")]
    public Color[] palette = CreatePalette();
    public Material material;
    public string sortingLayer = "Default";
    public int sortingOrder = -1;
    public float worldZ;

    [Header("Particle Motion (Static = no flags)")]
    public PixelTrailMotionMode motionMode;
    public PixelTrailDirectionSpace directionSpace = PixelTrailDirectionSpace.EmitterLocal;
    public Vector2 direction = Vector2.down;
    [Min(0f)] public float speed = 1f;
    public AnimationCurve speedOverLifetime = AnimationCurve.Linear(0f, 1f, 1f, 1f);
    public float inheritVelocityFactor = 1f;
    [Min(0f)] public float randomSpeedMin = 0.05f;
    [Min(0f)] public float randomSpeedMax = 0.2f;
    public int randomSeed = 12345;
    [Min(0f)] public float turbulenceStrength = 0.15f;
    [Min(0f)] public float turbulenceFrequency = 2f;
    [Min(0f)] public float turbulenceSpeed = 1f;
    [Min(1f), Tooltip("Birth bursts per second while a moving-particle emitter remains in one grid cell.")]
    public float stationaryEmissionRate = 30f;

    [Header("Scheduled Emission (Legacy preserves existing profiles)")]
    public PixelTrailEmissionMode emissionMode;
    [Min(0f), Tooltip("Logical particles per scaled second, not width-sized bursts.")]
    public float emissionRate = 180f;
    [Min(.0001f)] public float emissionSpacing = .035f;
    [Min(0f)] public float emissionMultiplier = 1f;
    public bool stationaryEmission = true;
    [Range(1, 4096)] public int maxEmissionsPerFrame = 512;

    [Header("Width (new emission modes)")]
    public PixelTrailWidthMode widthMode;
    public AnimationCurve widthOverLifetime = AnimationCurve.Linear(0, 1, 1, 1);
    [Range(1, 64)] public int maxWidth = 15;
    public PixelTrailWidthDistribution widthDistribution;

    [Header("Emission Spawn Area (scheduled emission)")]
    [Tooltip("Use a separate uniform birth span without changing width-over-lifetime motion. Off preserves the profile's existing birth positions.")]
    public bool overrideEmissionSpawnWidth;
    [Min(0f), Tooltip("Full birth span in world units, perpendicular to the actual emission direction. With Override enabled, 0 emits from the mount center. Scaled by the hull's Trail Width Multiplier.")]
    public float emissionSpawnWidth;

    [Header("Density (visibility, does not delete particles)")]
    public PixelTrailDensityMode densityMode;
    [Range(0f, 1f)] public float emissionDensity = 1f;
    public AnimationCurve densityOverLifetime = AnimationCurve.Linear(0, 1, 1, 1);
    public int densitySeed = 2468;

    [Header("Pixel Breakup (additional velocity, captured at birth)")]
    public bool breakupEnabled;
    [Range(0f, 1f)] public float breakupStart = .4f;
    [Range(.001f, 1f), Tooltip("Ramp duration as a fraction of Lifetime.")]
    public float breakupDuration = .25f;
    [Min(0f)] public float breakupStrength = 1f;
    [Min(0f)] public float breakupSpeedMin = .15f;
    [Min(0f)] public float breakupSpeedMax = .65f;
    public PixelTrailBreakupDirection breakupDirection;
    [Tooltip("World-space direction for Directional breakup. Captured at birth.")]
    public Vector2 breakupVector = Vector2.right;
    [Range(0f, 1f), Tooltip("Edge start = Start × (1 - Bias × abs(transverse coordinate)). Core keeps Start.")]
    public float breakupEdgeBias = .65f;
    public int breakupSeed = 13579;

    [Header("Dithering Fade (binary visibility; palette alpha ignored)")]
    public PixelTrailFadeMode fadeMode;
    [Range(0f, 1f)] public float fadeStart = .35f;
    [Range(0f, 1f)] public float fadeEnd = 1f;
    [Tooltip("Disappearance intensity 0..1 over the Start–End interval. End always hides all pixels.")]
    public AnimationCurve fadeOverLifetime = AnimationCurve.Linear(0, 0, 1, 1);
    public int ditherSeed = 97531;

    [Header("Discrete Color Over Lifetime")]
    public PixelTrailColorMode colorMode;
    [Tooltip("X = normalized lifetime; Y = palette index 0..15, rounded and clamped. No RGB interpolation.")]
    public AnimationCurve paletteIndexOverLifetime = AnimationCurve.Linear(0, 0, 1, 15);

    [Header("Coherent Spatial Noise (birth-position field, not fluid advection)")]
    public bool spatialNoiseEnabled;
    [Min(0f), Tooltip("Field cycles per world unit.")]
    public float noiseScale = 1f;
    [Min(0f), Tooltip("Field velocity in world units per second.")]
    public float noiseStrength = .3f;
    [Min(0f), Tooltip("Field cycles per scaled second.")]
    public float noiseEvolutionSpeed = .4f;
    public int noiseSeed = 8642;

    [Header("Additional Visual Layers (None preserves existing effects)")]
    public PixelTrailCompositionSettings composition = new();

    public bool HasParticleMotion => motionMode != PixelTrailMotionMode.Static || breakupEnabled || spatialNoiseEnabled;

    public Color32 Evaluate(float age)
    {
        float t = Mathf.Clamp01(age / Mathf.Max(0.01f, lifetime));
        int index = colorMode == PixelTrailColorMode.Legacy ? Mathf.Clamp(Mathf.FloorToInt(t * 16), 0, 15)
            : Mathf.Clamp(Mathf.RoundToInt(paletteIndexOverLifetime.Evaluate(t)), 0, 15);
        return palette[index];
    }

    public bool IsValid => cellSize >= 0.001f && lifetime >= 0.01f && width >= 1 && width <= 15
        && maxActiveCells >= 1 && maxActiveCells <= 16000 && teleportThreshold > 0f
        && (composition == null || composition.IsValid)
        && palette != null && palette.Length == 16 && material != null
        && speed >= 0f && randomSpeedMin >= 0f && randomSpeedMax >= randomSpeedMin
        && turbulenceStrength >= 0f && turbulenceFrequency >= 0f && turbulenceSpeed >= 0f
        && stationaryEmissionRate >= 1f && speedOverLifetime != null
        && emissionRate >= 0f && emissionSpacing >= .0001f && emissionMultiplier >= 0f
        && (!overrideEmissionSpawnWidth || emissionMode != PixelTrailEmissionMode.Legacy
            && emissionSpawnWidth >= 0f && !float.IsInfinity(emissionSpawnWidth))
        && maxEmissionsPerFrame >= 1 && maxEmissionsPerFrame <= 4096
        && maxWidth >= 1 && maxWidth <= 64 && widthOverLifetime != null && densityOverLifetime != null
        && emissionDensity >= 0f && emissionDensity <= 1f
        && (!breakupEnabled || breakupStart >= 0 && breakupStart <= 1 && breakupDuration >= .001f && breakupDuration <= 1
            && breakupStrength >= 0 && breakupSpeedMin >= 0 && breakupSpeedMax >= breakupSpeedMin
            && breakupEdgeBias >= 0 && breakupEdgeBias <= 1
            && (breakupDirection != PixelTrailBreakupDirection.Directional || breakupVector.sqrMagnitude > .000001f))
        && (fadeMode == PixelTrailFadeMode.Legacy || fadeStart >= 0 && fadeEnd >= fadeStart && fadeEnd <= 1 && fadeOverLifetime != null)
        && (colorMode == PixelTrailColorMode.Legacy || paletteIndexOverLifetime != null)
        && (!spatialNoiseEnabled || noiseScale >= 0 && noiseStrength >= 0 && noiseEvolutionSpeed >= 0);

    private void OnValidate()
    {
        if (palette == null) palette = CreatePalette();
        if (palette.Length != 16) Array.Resize(ref palette, 16);
    }

    private static Color[] CreatePalette()
    {
        var colors = new Color[16];
        for (int i = 0; i < colors.Length; i++)
        {
            float t = 1f - i / 15f;
            colors[i] = new Color(0.08f * t, 0.65f * t, t, i == 15 ? 0f : 1f);
        }
        return colors;
    }
}

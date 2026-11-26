using System;
using UnityEngine;

public enum PixelTrailVisualEffect { None, Electric, Crystal, Digital, Glitch, Ghost }
[Flags] public enum PixelTrailCrystalShapes { Diamond = 1, Shard = 2, Prism = 4 }
[Flags] public enum PixelTrailGlyphs { Zero = 1, One = 2, Square = 4, Block = 8 }

[Serializable] public sealed class PixelTrailElectricSettings
{
    [Range(0, 120)] public float arcFrequency = 22;
    [Range(3, 32)] public int arcLength = 16;
    [Range(2, 12)] public int segments = 6;
    [Range(0, 1)] public float branchProbability = .4f;
    [Range(0, 8), Tooltip("Discrete palette-index boost during the initial flash.")] public int flashIntensity = 4;
    [Range(.02f, 1)] public float arcLifetime = .18f;
    [Range(1, 60)] public float shapeRefreshRate = 18;
}
[Serializable] public sealed class PixelTrailCrystalSettings
{
    [Range(0, 120)] public float fragmentRate = 14;
    [Range(.25f, 3)] public float fragmentSize = 1;
    public PixelTrailCrystalShapes shapeVariants = (PixelTrailCrystalShapes)7;
    [Range(-360, 360)] public float rotationSpeed = 100;
    [Range(.02f, 2)] public float breakupDelay = .38f;
    [Range(1, 16)] public int secondaryParticleCount = 7;
    [Range(.05f, 2)] public float secondaryLifetime = .5f;
    [Range(0, 2)] public float secondarySpeed = .22f;
}
[Serializable] public sealed class PixelTrailDigitalSettings
{
    public PixelTrailGlyphs glyphSelection = (PixelTrailGlyphs)15;
    [Range(0, 120)] public float symbolFrequency = 18;
    [Range(1, 8)] public int positionQuantization = 2;
    [Range(.1f, 3)] public float symbolLifetime = .85f;
    [Range(.1f, 8), Tooltip("Higher values disintegrate symbols earlier.")] public float disintegrationRate = 1.8f;
    [Range(0, 30)] public float jumpFrequency = 7;
}
[Serializable] public sealed class PixelTrailGlitchSettings
{
    [Range(.1f, 30)] public float glitchFrequency = 9;
    [Range(0, 24), Tooltip("Horizontal displacement in source-profile grid cells.")] public int horizontalDisplacement = 7;
    [Range(0, 1)] public float duplicateProbability = .4f;
    [Range(.02f, .5f)] public float distortionDuration = .09f;
    public Vector2Int fragmentSize = new Vector2Int(7, 2);
}
[Serializable] public sealed class PixelTrailGhostSettings
{
    [Range(0, 60)] public float ghostSpawnRate = 8;
    [Range(.25f, 3)] public float ghostSize = 1;
    [Range(0, 2)] public float driftStrength = .12f;
    [Range(0, 20)] public float animationSpeed = 5;
    [Range(.1f, 3)] public float ghostLifetime = 1.1f;
    [Range(.05f, 3)] public float dissolveDuration = .65f;
}

/// <summary>One authored composition: existing pixel flow plus bounded analytic visual elements.</summary>
[Serializable] public sealed class PixelTrailCompositionSettings
{
    public PixelTrailVisualEffect effect;
    [Range(1, 256)] public int maxActiveElements = 96;
    [Range(1, 128)] public int maxBirthsPerFrame = 48;
    [Range(32, 8192), Tooltip("Hard extra-quad budget shared by every engine in this Host group.")] public int maxVisualQuads = 3072;
    public int seed = 81357;
    public PixelTrailElectricSettings electric = new();
    public PixelTrailCrystalSettings crystal = new();
    public PixelTrailDigitalSettings digital = new();
    public PixelTrailGlitchSettings glitch = new();
    public PixelTrailGhostSettings ghost = new();

    public bool IsValid
    {
        get
        {
            if (effect == PixelTrailVisualEffect.None) return true;
            if (maxActiveElements < 1 || maxActiveElements > 256 || maxBirthsPerFrame < 1 || maxBirthsPerFrame > 128
                || maxVisualQuads < 32 || maxVisualQuads > 8192) return false;
            switch (effect)
            {
                case PixelTrailVisualEffect.Electric:
                    return electric != null && Valid(electric.arcFrequency, 0, 120) && electric.arcLength >= 3 && electric.arcLength <= 32
                        && electric.segments >= 2 && electric.segments <= 12 && Valid(electric.branchProbability, 0, 1)
                        && electric.flashIntensity >= 0 && electric.flashIntensity <= 8 && Valid(electric.arcLifetime, .02f, 1) && Valid(electric.shapeRefreshRate, 1, 60);
                case PixelTrailVisualEffect.Crystal:
                    return crystal != null && Valid(crystal.fragmentRate, 0, 120) && Valid(crystal.fragmentSize, .25f, 3)
                        && ((int)crystal.shapeVariants & 7) != 0 && Valid(crystal.rotationSpeed, -360, 360)
                        && Valid(crystal.breakupDelay, .02f, 2) && crystal.secondaryParticleCount >= 1 && crystal.secondaryParticleCount <= 16
                        && Valid(crystal.secondaryLifetime, .05f, 2) && Valid(crystal.secondarySpeed, 0, 2);
                case PixelTrailVisualEffect.Digital:
                    return digital != null && ((int)digital.glyphSelection & 15) != 0 && Valid(digital.symbolFrequency, 0, 120)
                        && digital.positionQuantization >= 1 && digital.positionQuantization <= 8 && Valid(digital.symbolLifetime, .1f, 3)
                        && Valid(digital.disintegrationRate, .1f, 8) && Valid(digital.jumpFrequency, 0, 30);
                case PixelTrailVisualEffect.Glitch:
                    return glitch != null && Valid(glitch.glitchFrequency, .1f, 30) && glitch.horizontalDisplacement >= 0 && glitch.horizontalDisplacement <= 24
                        && Valid(glitch.duplicateProbability, 0, 1) && Valid(glitch.distortionDuration, .02f, .5f)
                        && glitch.fragmentSize.x >= 1 && glitch.fragmentSize.x <= 16 && glitch.fragmentSize.y >= 1 && glitch.fragmentSize.y <= 8;
                case PixelTrailVisualEffect.Ghost:
                    return ghost != null && Valid(ghost.ghostSpawnRate, 0, 60) && Valid(ghost.ghostSize, .25f, 3)
                        && Valid(ghost.driftStrength, 0, 2) && Valid(ghost.animationSpeed, 0, 20)
                        && Valid(ghost.ghostLifetime, .1f, 3) && Valid(ghost.dissolveDuration, .05f, 3);
                default: return false;
            }
        }
    }
    private static bool Valid(float value, float min, float max) => value >= min && value <= max;
}

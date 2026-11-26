using System;
using System.Collections.Generic;
using UnityEngine;

public enum EnemyLaserLengthMode { ToScreenEdge, Custom }
public enum EnemyLaserPredictionMode { FullAnimation, FutureState, InitialPosition }
public enum EnemyLaserDamageMode { OnContact, Periodic }

[Serializable]
public sealed class EnemyLaserGeometry
{
    [SerializeField] private EnemyLaserLengthMode lengthMode;
    [SerializeField, Min(0f), Tooltip("Total beam distance, including all Bounce segments.")] private float laserLength = 10f;
    [SerializeField, Tooltip("Added to the distance to the first screen edge. Positive values allow Bounce to continue beyond that edge.")] private float lengthOffset;
    [SerializeField, Min(0f)] private float laserWidth = .15f;
    [SerializeField, Tooltip("World-space offset from the resolved emission point. Fan/Stack keep their existing emission geometry.")]
    private Vector2 laserOffset;
    [SerializeField] private bool constantWidth = true;
    [SerializeField] private AnimationCurve widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 1f);
    [SerializeField] private bool constantLength = true;
    [SerializeField] private AnimationCurve lengthCurve = AnimationCurve.Linear(0f, 1f, 1f, 1f);

    public EnemyLaserLengthMode LengthMode => lengthMode;
    public float LaserLength => Mathf.Max(0f, laserLength);
    public float LengthOffset => lengthOffset;
    public float LaserWidth => Mathf.Max(0f, laserWidth);
    public Vector2 LaserOffset => laserOffset;
    public bool ConstantWidth => constantWidth;
    public bool ConstantLength => constantLength;
    public float WidthAt(float normalizedTime) => LaserWidth * (constantWidth ? 1f : Curve(widthCurve, normalizedTime));
    public float LengthAt(float baseLength, float normalizedTime) => baseLength * (constantLength ? 1f : Curve(lengthCurve, normalizedTime));
    private static float Curve(AnimationCurve curve, float time)
        => Mathf.Max(0f, curve != null && curve.length > 0 ? curve.Evaluate(Mathf.Clamp01(time)) : 1f);
    public float ResolveLength(Vector3 start, Vector3 direction, Rect bounds)
        => lengthMode == EnemyLaserLengthMode.Custom ? LaserLength
            : Mathf.Max(0f, EnemyLaserGeometryUtility.ToScreenEdge(start, direction, bounds) + lengthOffset);

    public EnemyLaserGeometry Copy() => new EnemyLaserGeometry
    {
        lengthMode = lengthMode, laserLength = laserLength, lengthOffset = lengthOffset,
        laserWidth = laserWidth, laserOffset = laserOffset, constantWidth = constantWidth, constantLength = constantLength,
        widthCurve = Clone(widthCurve), lengthCurve = Clone(lengthCurve)
    };
    private static AnimationCurve Clone(AnimationCurve curve) => curve == null ? null
        : new AnimationCurve(curve.keys) { preWrapMode = curve.preWrapMode, postWrapMode = curve.postWrapMode };
}

[Serializable]
public sealed class EnemyLaserActivityPhase
{
    public bool active = true;
    [Min(0f)] public float duration = .5f;
    public RandomFloatRange durationRandom = new();
    public EnemyLaserActivityPhase Copy() => new() { active = active, duration = duration, durationRandom = durationRandom?.Copy() ?? new() };
}

[Serializable]
public sealed class EnemyLaserActivitySequence
{
    [SerializeField] private bool enableActivitySequence;
    [SerializeField, Tooltip("Repeat ON/OFF phases until Laser Duration ends. The same beam and rotation state are kept.")]
    private bool repeatUntilLaserDuration;
    [SerializeField, Tooltip("With Rotate Only During Attack: hold the shared layout angle during OFF phases. Other active following lasers can keep it rotating.")]
    private bool pauseRotationDuringInactivePhases;
    public bool PauseRotationDuringInactivePhases => pauseRotationDuringInactivePhases;
    public bool RepeatUntilLaserDuration => repeatUntilLaserDuration;
    [SerializeField] private List<EnemyLaserActivityPhase> phases = new();
    public bool Enabled => enableActivitySequence;
    public EnemyLaserActivityTimeline Sample(uint seed, float laserDuration = 0f)
    {
        if (!enableActivitySequence) return null;
        int count = phases?.Count ?? 0;
        var resolved = new EnemyLaserActivityTimeline.Phase[count];
        float end = 0f;
        for (int i = 0; i < count; i++)
        {
            var phase = phases[i];
            float duration = phase?.duration ?? 0f;
            if (phase?.durationRandom?.enabled == true)
                duration = phase.durationRandom.Sample01(NumericRandomStream.At(seed ^ 0x32a715e9u, i), 0f);
            duration = float.IsFinite(duration) ? Mathf.Max(0f, duration) : 0f;
            end = (float)Math.Min(float.MaxValue, (double)end + duration);
            resolved[i] = new EnemyLaserActivityTimeline.Phase { End = end, Active = phase?.active == true };
        }
        EnemyLaserActivityPhase[] repeated = null;
        if (repeatUntilLaserDuration && end > 0f)
        {
            repeated = new EnemyLaserActivityPhase[count];
            for (int i = 0; i < count; i++) repeated[i] = phases[i]?.Copy() ?? new();
        }
        return new EnemyLaserActivityTimeline(resolved, end, repeated, seed, laserDuration);
    }
    public EnemyLaserActivitySequence Copy()
    {
        var copy = new EnemyLaserActivitySequence { enableActivitySequence = enableActivitySequence, repeatUntilLaserDuration = repeatUntilLaserDuration, pauseRotationDuringInactivePhases = pauseRotationDuringInactivePhases };
        if (phases != null) foreach (var phase in phases) copy.phases.Add(phase?.Copy() ?? new());
        return copy;
    }
}

// One sampled passage through the authored phases. Live state and forecasts read the same
// immutable schedule; neither a frame update nor a seek can consume gameplay RNG.
public sealed class EnemyLaserActivityTimeline
{
    public struct Phase { public float End; public bool Active; }
    private readonly Phase[] phases;
    public readonly float Duration;
    private readonly EnemyLaserActivityPhase[] repeated;
    private readonly List<Phase> repeatedTimeline;
    private readonly uint seed;
    private uint cycle;
    private float resolvedEnd;
    private bool exhausted;
    public EnemyLaserActivityTimeline(Phase[] phases, float duration, EnemyLaserActivityPhase[] repeated = null, uint seed = 0, float laserDuration = 0)
    {
        this.phases = phases; this.repeated = repeated; this.seed = seed;
        Duration = repeated == null ? duration : Mathf.Max(0, laserDuration);
        if (repeated != null) { repeatedTimeline = new List<Phase>(phases); resolvedEnd = duration; }
    }
    // Future queries may materialize deterministic phase records, never advance a
    // play cursor or consume live RNG. Snapshots retain this same resolved table.
    private void ResolveThrough(float elapsed)
    {
        while (!exhausted && elapsed >= resolvedEnd && resolvedEnd < Duration)
        {
            float previous = resolvedEnd;
            cycle++;
            for (int i = 0; i < repeated.Length; i++)
            {
                var phase = repeated[i];
                float seconds = phase.durationRandom?.enabled == true
                    ? phase.durationRandom.Sample01(NumericRandomStream.At(seed ^ 0x32a715e9u, unchecked((int)(cycle * (uint)repeated.Length + (uint)i))), 0)
                    : phase.duration;
                seconds = float.IsFinite(seconds) ? Mathf.Max(0, seconds) : 0;
                resolvedEnd = (float)Math.Min(float.MaxValue, (double)resolvedEnd + seconds);
                repeatedTimeline.Add(new Phase { End = resolvedEnd, Active = phase.active });
            }
            exhausted = resolvedEnd <= previous;
        }
    }
    public bool IsActive(float elapsed)
    {
        if (elapsed < 0f || elapsed >= Duration) return false;
        if (repeatedTimeline != null) ResolveThrough(elapsed);
        int count = repeatedTimeline?.Count ?? phases.Length;
        int low = 0, high = count;
        while (low < high)
        {
            int middle = low + (high - low) / 2;
            if (elapsed < (repeatedTimeline != null ? repeatedTimeline[middle].End : phases[middle].End)) high = middle; else low = middle + 1;
        }
        return low < count && (repeatedTimeline != null ? repeatedTimeline[low].Active : phases[low].Active);
    }
    // Next ON range intersecting the query; shared by the existing rotation clock and forecasts.
    public bool TryGetActiveRange(float from, float to, out float start, out float end)
    {
        start = end = 0f;
        from = Mathf.Max(0f, from); to = Mathf.Min(Duration, to);
        if (from >= to) return false;
        if (repeatedTimeline != null) ResolveThrough(to);
        int count = repeatedTimeline?.Count ?? phases.Length;
        int low = 0, high = count;
        while (low < high)
        {
            int middle = low + (high - low) / 2;
            if ((repeatedTimeline != null ? repeatedTimeline[middle].End : phases[middle].End) <= from) low = middle + 1;
            else high = middle;
        }
        for (int i = low; i < count; i++)
        {
            var phase = repeatedTimeline != null ? repeatedTimeline[i] : phases[i];
            float begin = i == 0 ? 0f : (repeatedTimeline != null ? repeatedTimeline[i - 1].End : phases[i - 1].End);
            if (begin >= to) break;
            if (!phase.Active || phase.End <= begin) continue;
            start = Mathf.Max(from, begin); end = Mathf.Min(to, phase.End); return true;
        }
        return false;
    }
    public bool TryGetUpcomingActiveStart(float elapsed, float lead, out float start)
    {
        start = 0;
        if (lead <= 0 || elapsed < 0 || elapsed >= Duration || IsActive(elapsed)) return false;
        float limit = Mathf.Min(Duration, elapsed + lead);
        if (repeatedTimeline != null) ResolveThrough(limit);
        int count = repeatedTimeline?.Count ?? phases.Length;
        int low = 0, high = count;
        while (low < high)
        {
            int middle = low + (high - low) / 2;
            if (elapsed < (repeatedTimeline != null ? repeatedTimeline[middle].End : phases[middle].End)) high = middle;
            else low = middle + 1;
        }
        for (int i = low; i < count; i++)
        {
            var phase = repeatedTimeline != null ? repeatedTimeline[i] : phases[i];
            float begin = i == 0 ? 0 : (repeatedTimeline != null ? repeatedTimeline[i - 1].End : phases[i - 1].End);
            if (begin > limit || begin >= Duration) break;
            if (phase.Active && phase.End > begin) { start = begin; return true; }
        }
        return false;
    }
    public bool EndsActive
    {
        get
        {
            if (repeatedTimeline != null) return IsActive(Mathf.Max(0, Duration - Mathf.Max(.000001f, Duration * .0000001f)));
            for (int i = phases.Length - 1; i >= 0; i--)
                if (phases[i].End > (i > 0 ? phases[i - 1].End : 0f)) return phases[i].Active;
            return false;
        }
    }
}

[Serializable]
public sealed class EnemyLaserSettings : ISerializationCallbackReceiver
{
    [SerializeField] private EnemyLaserGeometry geometry = new();
    [SerializeField] private EnemyLaserActivitySequence activitySequence = new();
    public EnemyLaserActivitySequence ActivitySequence => activitySequence ??= new();
    [SerializeField, Min(.01f)] private float laserDuration = 2f;
    [SerializeField, Min(0f), Tooltip("Silent delay before Telegraph (if enabled), then activation.")]
    private float activationDelay;
    [SerializeField, Min(0f)] private float fadeInDuration = .1f;
    [SerializeField, Min(0f), Tooltip("Visual tail after the active duration; the fading tail does not deal damage.")]
    private float fadeOutDuration = .2f;
    [SerializeField, Tooltip("Trace to the boundary after the configured number of bounces. Uses the existing bounce count even when its manual limit is disabled; manual length and length curves are ignored.")]
    private bool autoLengthForBounces;
    public bool AutoLengthForBounces => autoLengthForBounces;
    [SerializeField] private bool followOrigin;
    [SerializeField] private bool followLayoutRotation;
    [SerializeField, Tooltip("For a finite By Angle layout: use rotation completion instead of Laser Duration. Invalid, unbound or already completed rotation uses Laser Duration; the source angle is not reset.")]
    private bool completeFullRotationBeforeEndingAttack;
    [SerializeField, Tooltip("Applies to non-enemy sources. Enemy-owned lasers always cancel when the owning enemy dies or disappears.")]
    private bool surviveSourceDestruction = true;
    [SerializeField, Min(0f)] private float damage = 1f;
    [SerializeField] private EnemyLaserDamageMode damageMode;
    [SerializeField, Min(.01f)] private float damageInterval = .5f;
    [SerializeField] private bool enableTelegraph = true;
    [SerializeField] private EnemyLaserPredictionMode predictionMode = EnemyLaserPredictionMode.FutureState;
    [SerializeField, Min(0f), Tooltip("Show the single laser attack state this many seconds ahead. Source translation uses its current position when future motion is unknown.")]
    private float predictionOffset = .5f;
    [SerializeField, Tooltip("Keep the future direction guide visible through OFF phases without dealing damage. The guide still ends with the attack.")]
    private bool showDuringInactivePhases;
    public bool ShowDuringInactivePhases => showDuringInactivePhases;
    [SerializeField, HideInInspector] private bool predictionModeSerialized;
    public EnemyLaserPredictionMode PredictionMode => predictionMode;
    public float PredictionOffset => float.IsFinite(predictionOffset) ? Mathf.Max(0f, predictionOffset) : 0f;
    public bool FutureStatePrediction => EnableTelegraph && predictionMode == EnemyLaserPredictionMode.FutureState;
    [SerializeField] private bool overrideTelegraphGeometry;
    [SerializeField] private EnemyLaserGeometry telegraphGeometry = new();
    [SerializeField, Min(0f), Tooltip("Warning lead time. Full Animation with attack-only following rotation uses the planned sweep duration instead; Future State uses this duration directly.")] private float telegraphDuration = 1f;
    [SerializeField, Min(.01f), Tooltip("Telegraph animation playback speed. Animation duration is divided by this value, then Hold After Animation is added. Does not change combat rotation.")]
    private float animationSpeedMultiplier = 1f;
    public float AnimationSpeedMultiplier => float.IsFinite(animationSpeedMultiplier) && animationSpeedMultiplier > 0f ? animationSpeedMultiplier : 1f;
    [SerializeField, Min(0f), Tooltip("Hold the completed warning before firing. Editing this field enables Animation / Speed + Hold timing for legacy attacks.")]
    private float holdAfterAnimation = .25f;
    [SerializeField, HideInInspector] private bool telegraphPhasesSerialized;
    [SerializeField, HideInInspector] private bool legacyTelegraphTiming;
    public float HoldAfterAnimation => float.IsFinite(holdAfterAnimation) ? Mathf.Max(0f, holdAfterAnimation) : 0f;
    public bool LegacyTelegraphTiming => legacyTelegraphTiming;
    public float TelegraphAnimationDuration(float duration) => predictionMode != EnemyLaserPredictionMode.FullAnimation || legacyTelegraphTiming ? duration : duration / AnimationSpeedMultiplier;
    public float TelegraphWarningDuration(float duration) => TelegraphAnimationDuration(duration) + (EnableTelegraph && predictionMode == EnemyLaserPredictionMode.FullAnimation ? HoldAfterAnimation : 0f);
    public void OnBeforeSerialize() { telegraphPhasesSerialized = true; predictionModeSerialized = true; }
    public void OnAfterDeserialize()
    {
        if (!predictionModeSerialized)
        {
            predictionMode = EnemyLaserPredictionMode.FullAnimation;
            predictionModeSerialized = true;
        }
        if (telegraphPhasesSerialized) return;
        holdAfterAnimation = 0f;
        legacyTelegraphTiming = true;
        telegraphPhasesSerialized = true;
    }
    [SerializeField] private Color telegraphColor = Color.red;
    [SerializeField, Range(0f, 1f)] private float telegraphOpacity = .3f;
    [SerializeField, Min(0f)] private float telegraphFadeIn = .1f;
    [SerializeField, Min(0f)] private float telegraphFadeOut = .1f;

    public EnemyLaserGeometry Geometry => geometry ??= new();
    public EnemyLaserGeometry TelegraphGeometry => overrideTelegraphGeometry ? telegraphGeometry ??= new() : Geometry;
    public float LaserDuration => Mathf.Max(.01f, laserDuration);
    public float ActivationDelay => Mathf.Max(0f, activationDelay);
    public float FadeInDuration => Mathf.Max(0f, fadeInDuration);
    public float FadeOutDuration => Mathf.Max(0f, fadeOutDuration);
    public bool FollowOrigin => followOrigin;
    public bool FollowLayoutRotation => followLayoutRotation;
    public bool CompleteFullRotationBeforeEndingAttack => completeFullRotationBeforeEndingAttack;
    public bool SurviveSourceDestruction => surviveSourceDestruction;
    public float Damage => Mathf.Max(0f, damage);
    public EnemyLaserDamageMode DamageMode => damageMode;
    public float DamageInterval => Mathf.Max(.01f, damageInterval);
    public bool EnableTelegraph => enableTelegraph;
    public float TelegraphDuration => enableTelegraph ? Mathf.Max(0f, telegraphDuration) : 0f;
    public Color TelegraphColor => telegraphColor;
    public float TelegraphOpacity => Mathf.Clamp01(telegraphOpacity);
    public float TelegraphFadeIn => Mathf.Max(0f, telegraphFadeIn);
    public float TelegraphFadeOut => Mathf.Max(0f, telegraphFadeOut);
    public float ActiveStart => ActivationDelay + TelegraphWarningDuration(TelegraphDuration);
    public float TotalDuration => ActiveStart + LaserDuration + FadeOutDuration;

    public EnemyLaserSettings Copy() => new EnemyLaserSettings
    {
        autoLengthForBounces = autoLengthForBounces, geometry = Geometry.Copy(), activitySequence = ActivitySequence.Copy(), laserDuration = laserDuration, activationDelay = activationDelay,
        fadeInDuration = fadeInDuration, fadeOutDuration = fadeOutDuration, followOrigin = followOrigin, followLayoutRotation = followLayoutRotation,
        completeFullRotationBeforeEndingAttack = completeFullRotationBeforeEndingAttack,
        surviveSourceDestruction = surviveSourceDestruction, damage = damage, damageMode = damageMode,
        damageInterval = damageInterval, enableTelegraph = enableTelegraph, overrideTelegraphGeometry = overrideTelegraphGeometry,
        telegraphGeometry = telegraphGeometry?.Copy(), telegraphDuration = telegraphDuration,
        predictionMode = predictionMode, predictionOffset = predictionOffset, showDuringInactivePhases = showDuringInactivePhases, predictionModeSerialized = predictionModeSerialized,
        animationSpeedMultiplier = animationSpeedMultiplier, holdAfterAnimation = holdAfterAnimation,
        telegraphPhasesSerialized = telegraphPhasesSerialized, legacyTelegraphTiming = legacyTelegraphTiming,
        telegraphColor = telegraphColor, telegraphOpacity = telegraphOpacity,
        telegraphFadeIn = telegraphFadeIn, telegraphFadeOut = telegraphFadeOut
    };
}

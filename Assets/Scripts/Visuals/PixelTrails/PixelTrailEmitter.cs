using UnityEngine;

public sealed class PixelTrailEmitter : MonoBehaviour
{
    public PixelTrailSystem system;
    [Tooltip("Real owning ship. Null permits standalone effects and the demo.")]
    public ParentShip owner;
    public bool emitting = true;
    public bool clearOnStop = true;
    [Tooltip("Ship integrations sustain time emission while stopped, even with a distance-only profile.")]
    public bool sustainWhileStationary;
    [Min(0)] public float intensityMultiplier = 1f;
    public bool overrideDirection;
    public Vector2 localDirection = Vector2.down;
    public long TotalEmitted { get; private set; }
    private float sampledIntensity = 1f;
    private bool requiresOwner;
    private float[] emissionBySpeed;
    private float referenceSpeed = 1f;
    private float minimumEmissionScale = .1f;
    private bool hasPrevious;
    private Vector2 previous;
    private float previousTime;
    private int id;
    private float nextStationaryBirth;
    [Tooltip("Explicit deterministic seed offset for this emitter, independent of Unity instance IDs.")]
    public int seedOffset;
    private readonly PixelTrailEmissionScheduler scheduler = new PixelTrailEmissionScheduler();
    private Quaternion previousRotation;
    public int DroppedEmissionsLastFrame { get; private set; }

    private void Awake() { id = GetInstanceID(); requiresOwner = owner != null; }
#if UNITY_EDITOR
    public void InitializeEditorPreview() => Awake();
#endif
    private void Start()
    {
        if (system == null) { Debug.LogError("Pixel trail emitter needs an explicit system reference.", this); enabled = false; }
    }
    private void OnEnable()
    {
        if (system != null) system.Register(this);
        ResetPath();
    }

    public void BindSystem(PixelTrailSystem target, ParentShip ship)
    {
        if (system != null && system != target) system.Unregister(this);
        system = target; owner = ship; requiresOwner = ship != null;
        if (isActiveAndEnabled && system != null) system.Register(this);
        ResetPath();
    }

    public void ConfigureSpeedResponse(AnimationCurve multiplier, float speedReference, float minimumScale)
    {
        if (multiplier == null) { emissionBySpeed = null; return; }
        if (emissionBySpeed == null) emissionBySpeed = new float[33];
        referenceSpeed = Mathf.Max(.001f, speedReference);
        minimumEmissionScale = Mathf.Max(.01f, minimumScale);
        for (int i = 0; i < emissionBySpeed.Length; i++) emissionBySpeed[i] = Mathf.Clamp(multiplier.Evaluate(i / 32f), minimumEmissionScale, 8f);
    }

    private float EmissionScale(float speed)
    {
        if (emissionBySpeed == null) return 1f;
        float sample = Mathf.Clamp01(speed / referenceSpeed) * 32;
        int lower = Mathf.Min((int)sample, 31);
        return Mathf.Max(minimumEmissionScale, Mathf.Lerp(emissionBySpeed[lower], emissionBySpeed[lower + 1], sample - lower));
    }
    private void OnDisable()
    {
        if (system != null) { StopTrail(); system.Unregister(this); }
    }

    public void ResetPath() { hasPrevious = false; scheduler.Reset(); DroppedEmissionsLastFrame = 0; }
    public void ClearTrail()
    {
        if (system != null) system.ClearOwner(id);
        ResetPath();
    }
    private void StopTrail()
    {
        if (clearOnStop) ClearTrail();
        else ResetPath();
    }

    internal void Sample(float now)
    {
        if (system == null || system.Buffer == null) return;
        float intensity = PixelTrailModifiers.NonNegative(intensityMultiplier);
        if (sampledIntensity != intensity) { ResetPath(); sampledIntensity = intensity; }
        if (intensity == 0) { ResetPath(); return; }
        long before = system.Buffer.TotalEmitted;
        SampleCore(now, intensity);
        TotalEmitted += system.Buffer.TotalEmitted - before;
    }

    public static Vector2 ResolveDirection(PixelTrailProfile profile, Quaternion rotation, bool useOverride, Vector2 direction)
    {
        if (useOverride) return rotation * (Vector3)direction;
        if (profile == null) return rotation * Vector3.down;
        return profile.directionSpace == PixelTrailDirectionSpace.World ? profile.direction : (Vector2)(rotation * (Vector3)profile.direction);
    }

    private void SampleCore(float now, float intensity)
    {
        if (owner != null) requiresOwner = true;
        if (!emitting || (requiresOwner && owner == null)
            || (owner != null && (!owner.IsVisible || owner.IsDestroyed || !owner.isActiveAndEnabled || owner.HasFullDamageProtection)))
        { if (hasPrevious) StopTrail(); return; }
        Vector2 current = transform.position;
        PixelTrailProfile p = system.Profile;
        bool jump = hasPrevious && (current - previous).sqrMagnitude > p.teleportThreshold * p.teleportThreshold;
        if (p.emissionMode != PixelTrailEmissionMode.Legacy || intensity != 1f)
        {
            SampleScheduled(current, now, jump, p, intensity);
            previous = current;
            previousTime = now;
            previousRotation = transform.rotation;
            hasPrevious = true;
            return;
        }
        Vector2Int to = PixelTrailBuffer.ToGrid(current, p.cellSize);
        Vector2Int from = hasPrevious && !jump ? PixelTrailBuffer.ToGrid(previous, p.cellSize) : to;
        Vector3 right = transform.right;
        Vector2 velocity = hasPrevious && !jump && now > previousTime
            ? (current - previous) / (now - previousTime) : Vector2.zero;
        Vector2 direction = ResolveDirection(p, transform.rotation, overrideDirection, localDirection);
        system.Buffer.BeginEmission(direction, velocity);
        bool moving = p.HasParticleMotion;
        bool stamp = !moving || !hasPrevious || jump || from != to || now >= nextStationaryBirth;
        if (stamp)
        {
            system.Buffer.Segment(from, to, id, hasPrevious && !jump ? previousTime : now, now,
                LegacyWidth(p), Mathf.Abs(right.x) >= Mathf.Abs(right.y));
            nextStationaryBirth = now + 1f / (p.stationaryEmissionRate * EmissionScale(velocity.magnitude));
        }
        previous = current;
        previousTime = now;
        previousRotation = transform.rotation;
        hasPrevious = true;
    }

    private int LegacyWidth(PixelTrailProfile p) => Mathf.Clamp(
        Mathf.RoundToInt(p.width * system.Modifiers.Width), 1, Mathf.Min(system.Buffer.Capacity, p.maxEmissionsPerFrame));

    private void SampleScheduled(Vector2 current, float now, bool jump, PixelTrailProfile p, float intensity)
    {
        DroppedEmissionsLastFrame = 0;
        if (!hasPrevious || jump) { scheduler.Reset(); return; }
        float duration = now - previousTime;
        if (duration <= 0f) return;
        Vector2 delta = current - previous;
        Vector2 velocity = delta / duration;
        bool legacy = p.emissionMode == PixelTrailEmissionMode.Legacy;
        if (legacy)
            scheduler.PrepareLegacyScaled(Mathf.Max(Mathf.Abs(delta.x), Mathf.Abs(delta.y)), duration, p,
                EmissionScale(velocity.magnitude) * intensity, Mathf.Max(1, p.maxEmissionsPerFrame / LegacyWidth(p)));
        else
            scheduler.PrepareScaled(delta.magnitude, duration, p, EmissionScale(velocity.magnitude) * intensity, sustainWhileStationary);
        DroppedEmissionsLastFrame = scheduler.DroppedEvents;
        while (scheduler.TryNext(out float fraction, out uint birthId))
        {
            Quaternion rotation = Quaternion.Slerp(previousRotation, transform.rotation, fraction);
            Vector2 direction = ResolveDirection(p, rotation, overrideDirection, localDirection);
            system.Buffer.BeginEmission(direction, velocity);
            Vector2 position = Vector2.LerpUnclamped(previous, current, fraction);
            float born = Mathf.LerpUnclamped(previousTime, now, fraction);
            if (legacy)
            {
                Vector2Int grid = PixelTrailBuffer.ToGrid(position, p.cellSize);
                Vector3 right = rotation * Vector3.right;
                system.Buffer.Segment(grid, grid, id, born, born, LegacyWidth(p), Mathf.Abs(right.x) >= Mathf.Abs(right.y));
            }
            else system.Buffer.EmitParticle(position, rotation * Vector3.right, id, born, unchecked(birthId + (uint)seedOffset));
        }
    }
}

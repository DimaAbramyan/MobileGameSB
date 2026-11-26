using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(1000)]
[RequireComponent(typeof(PixelTrailRenderer))]
public sealed class PixelTrailSystem : MonoBehaviour
{
    [SerializeField] private PixelTrailProfile profile;
    public PixelTrailProfile Profile => profile;
    private PixelTrailModifiers modifiers = PixelTrailModifiers.Identity;
    public PixelTrailModifiers Modifiers => modifiers;
    public float EffectiveLifetime => profile.lifetime * modifiers.Lifetime;
    public int EmitterCount => emitters.Count;
    public void SetProfileBeforeInitialization(PixelTrailProfile settings)
    {
        if (Buffer != null) throw new System.InvalidOperationException("Trail profile is already initialized.");
        profile = settings;
    }
    public void SetModifiersBeforeInitialization(PixelTrailModifiers settings)
    {
        if (Buffer != null) throw new System.InvalidOperationException("Trail modifiers are already initialized.");
        modifiers = settings;
    }
    public PixelTrailBuffer Buffer { get; private set; }
    private readonly List<PixelTrailEmitter> emitters = new List<PixelTrailEmitter>(8);
    private PixelTrailRenderer trailRenderer;
    private bool applicationPaused;
    private float clock;
    [System.NonSerialized] public bool useUnscaledPreviewTime;
    [SerializeField, Tooltip("CPU timings and managed allocation counters. Instrumentation runs only in Editor/Development builds.")]
    private bool diagnosticsEnabled;
    public PixelTrailMetrics Metrics { get; private set; }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
    private float rateTime;
    private long rateBirths;
#endif

    private void Awake()
    {
        trailRenderer = GetComponent<PixelTrailRenderer>();
        if (profile == null || !profile.IsValid)
        { Debug.LogError("Pixel trail requires a valid profile, 16 colors and a material.", this); enabled = false; return; }
        Buffer = new PixelTrailBuffer(profile.maxActiveCells);
        Buffer.ConfigureMotionWithModifiers(profile, modifiers);
        trailRenderer.Initialize(profile);
    }

    public void Register(PixelTrailEmitter emitter)
    {
        if (!emitters.Contains(emitter)) emitters.Add(emitter);
        Buffer?.Visuals?.RegisterSource(emitter.GetInstanceID());
    }
    public void Unregister(PixelTrailEmitter emitter)
    {
        emitters.Remove(emitter);
        Buffer?.Visuals?.UnregisterSource(emitter.GetInstanceID());
    }
    public void ClearOwner(int id) => Buffer?.ClearOwner(id);
    [ContextMenu("Clear Trail")]
    public void Clear()
    {
        Buffer?.Clear();
        for (int i = 0; i < emitters.Count; i++) emitters[i].ResetPath();
        if (trailRenderer != null) trailRenderer.Clear();
    }
    private void OnDisable() => Clear();
    private void OnApplicationPause(bool paused)
    {
        applicationPaused = paused;
        for (int i = 0; i < emitters.Count; i++) emitters[i].ResetPath();
    }
    private void LateUpdate()
    {
        if (Buffer == null) return;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        long start = 0, allocations = 0, beforeBirths = 0;
        if (diagnosticsEnabled)
        {
            start = System.Diagnostics.Stopwatch.GetTimestamp();
            allocations = System.GC.GetAllocatedBytesForCurrentThread();
            beforeBirths = Buffer.TotalEmitted;
        }
#endif
        float delta=useUnscaledPreviewTime?Time.unscaledDeltaTime:Time.deltaTime;
        if (applicationPaused || (!useUnscaledPreviewTime && Time.timeScale <= 0f) || delta <= 0f)
        {
            for (int i = 0; i < emitters.Count; i++) emitters[i].ResetPath();
            // The rig may still move via unscaled animation: retain world-space positions.
            trailRenderer.Draw(Buffer, profile, clock);
            return;
        }
        Simulate(delta);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        long afterParticles = diagnosticsEnabled ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
#endif
        trailRenderer.Draw(Buffer, profile, clock);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (diagnosticsEnabled)
        {
            long end = System.Diagnostics.Stopwatch.GetTimestamp();
            long bytes = System.GC.GetAllocatedBytesForCurrentThread() - allocations;
            double milliseconds = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            rateTime += Time.deltaTime;
            rateBirths += Buffer.TotalEmitted - beforeBirths;
            float rate = Metrics.EmittedPerSecond;
            if (rateTime >= 1f) { rate = rateBirths / rateTime; rateTime = 0; rateBirths = 0; }
            int dropped = 0;
            for (int i = 0; i < emitters.Count; i++) dropped += emitters[i].DroppedEmissionsLastFrame;
            Metrics = new PixelTrailMetrics
            {
                ActiveLogicalParticles = Buffer.Count, VisibleGridCells = trailRenderer.VisibleCellCount,
                EmittedPerSecond = rate, DroppedEmissions = dropped,
                ParticleUpdateMilliseconds = (afterParticles - start) * milliseconds,
                MeshBuildMilliseconds = (end - afterParticles) * milliseconds,
                TotalCpuMilliseconds = (end - start) * milliseconds, ManagedAllocatedBytes = bytes
            };
        }
#endif
    }
    private void Simulate(float delta)
    {
        clock += delta;
        Buffer.Visuals?.BeginFrame();
        Buffer.Expire(clock, EffectiveLifetime);
        for (int i = 0; i < emitters.Count; i++)
            if (emitters[i] != null && emitters[i].isActiveAndEnabled) emitters[i].Sample(clock);
        Buffer.Expire(clock, EffectiveLifetime);
        Buffer.UpdateMotion(clock);
    }

#if UNITY_EDITOR
    // Driven explicitly by the editor tool; gameplay components never use ExecuteAlways.
    public void InitializeEditorPreview()
    {
        if (Application.isPlaying) throw new System.InvalidOperationException("Edit Mode only.");
        if (Buffer == null) Awake();
    }

    public void TickEditorPreview(float delta)
    {
        if (Application.isPlaying || Buffer == null || delta <= 0f) return;
        Simulate(Mathf.Min(delta, .05f));
        trailRenderer.Draw(Buffer, profile, clock);
    }
#endif

}

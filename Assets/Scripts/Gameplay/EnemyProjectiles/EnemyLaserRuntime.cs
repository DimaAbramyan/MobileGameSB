using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.Rendering;

// A view of an already scheduled emission, not a projectile or a second scheduler.
public sealed class EnemyLaserPredictionTicket { public bool Cancelled; public int Order; }

public sealed class EnemyLaserSimulation : IComponentData { public EnemyLaserRuntime Runtime; }

[UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
[UpdateAfter(typeof(ProjectileLifetimeSystem))]
[UpdateBefore(typeof(EnemyChildAttackSystem))]
[UpdateBefore(typeof(ProjectileCleanupSystem))]
public partial class EnemyLaserSystem : SystemBase
{
    private readonly List<EnemyLaserRuntime> runtimes = new();
    protected override void OnUpdate()
    {
        runtimes.Clear();
        foreach (var owner in SystemAPI.Query<EnemyLaserSimulation>())
            runtimes.Add(owner.Runtime);
        // Tick can create/destroy reflected visual entities. Finish the owner query
        // first: structural changes are forbidden while its enumerator is alive.
        float time = (float)SystemAPI.Time.ElapsedTime;
        for (int i = 0; i < runtimes.Count; i++) runtimes[i].Tick(time);
        runtimes.Clear();
    }
}

// This is projectile lifetime/presentation, not an attack scheduler. Every beam arrives through the
// existing volley builder/spawner, including delayed Sector emissions and nested child attacks.
public sealed class EnemyLaserRuntime : IDisposable
{
    private readonly EntityManager manager;
    private readonly World world;
    private bool disposed;
    private int activeCount;
    private readonly EntityQuery registries;
    private readonly List<Beam> beams = new();
    private readonly Dictionary<(Camera, float), Rect> boundsCache = new();
    private float boundsTime = float.NaN;
    private readonly Mesh mesh;
    private readonly Material material;
    private readonly MaterialPropertyBlock properties = new();
    private readonly Entity template;
    private readonly Entity segmentTemplate;
    private sealed class Beam
    {
        public Entity Entity;
        public EnemyLaserSettings Settings;
        public EnemyLaserActivityTimeline Activity;
        public EnemyLaserOrigin Origin;
        public EnemyProjectileScreenSettings Screen;
        public Vector3 Position, Translation, Direction, ReleasedDirection;
        public Vector3 InitialWarningPosition, InitialWarningDirection;
        public float InitialWarningNormalized;
        public int PortalPathGeneration;
        public float InitialWarningAt = float.NaN, InitialAnchorAppliedAt = float.NaN;
        public EnemyLayoutLaserActivity.Interval LayoutInterval;
        public EnemyAttackCompletionTracker LayoutCompletion;
        public float BaseSize, Birth, ActiveBaseLength, TelegraphBaseLength, NextDamage;
        public bool Activated, WarningStarted, CompleteRotation;
        public EnemyLaserPredictionTicket PredictionTicket;
        public EnemyLayoutLaserActivity.Interval PredictedInterval;
        public readonly List<EnemyLaserState> PredictionSegments = new();
        public readonly List<Entity> PredictionVisuals = new();
        public Color PredictionColour;
        public float RotationEnd, RotationStart, ActiveDuration, WarningDuration, AnimationDuration, AnimationBaseDuration, ActiveStart, PreviewRate, PreviewDuration;
        public float EndedAt = float.NaN;
        public Color Colour, RenderColour;
        public readonly List<EnemyLaserState> Segments = new();
        public readonly List<Entity> VisualSegments = new();
        public readonly HashSet<int> Contacts = new();
        public readonly HashSet<int> CurrentContacts = new();
    }
    public SpatialPortalPair Portals { get; set; }
    public BattleAnomalySimulation PortalClock { get; set; }
    public Entity Template => template;
    public int Count => activeCount;

    public EnemyLaserRuntime(EntityManager manager)
    {
        this.manager = manager;
        world = manager.World;
        registries = manager.CreateEntityQuery(typeof(EnemyProjectileCollisionRegistryTag), typeof(EnemyProjectileCollisionTarget));
        mesh = new Mesh { name = "Enemy Laser Shared Quad", hideFlags = HideFlags.HideAndDontSave };
        mesh.vertices = new[] { new Vector3(-.5f, 0f), new Vector3(.5f, 0f), new Vector3(.5f, 1f), new Vector3(-.5f, 1f) };
        mesh.uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up };
        mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 }; mesh.RecalculateBounds();
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) throw new InvalidOperationException("Enemy Laser requires the project's URP Unlit shader.");
        material = new Material(shader) { name = "Enemy Laser Shared Material", enableInstancing = true,
            hideFlags = HideFlags.HideAndDontSave, renderQueue = (int)RenderQueue.Overlay + 99 };
        material.SetFloat("_Surface", 1f); material.SetFloat("_Blend", 0f);
        material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha); material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        material.SetInt("_ZWrite", 0); material.SetInt("_Cull", (int)CullMode.Off);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.SetColor("_BaseColor", Color.white);
        template = manager.CreateEntity(typeof(EnemyLaserState), typeof(EnemyProjectileStaticData),
            typeof(EnemyProjectileVisualStaticData), typeof(EnemyProjectileMovement), typeof(EnemyProjectileVelocity),
            typeof(EnemyProjectilePreviousPosition), typeof(EnemyProjectileResolution), typeof(EnemyProjectileDamage),
            typeof(EnemyProjectileRemainingLifetime), typeof(LocalTransform), typeof(PostTransformMatrix),
            typeof(EnemyChildAttackLifetimeHold), typeof(EnemyChildAttackLineage), typeof(EnemyProjectileScreenState),
            typeof(EnemyChildAttackScreenHold), typeof(Prefab));
        manager.SetComponentEnabled<EnemyChildAttackLifetimeHold>(template, false);
        manager.SetComponentEnabled<EnemyChildAttackScreenHold>(template, false);
        manager.SetComponentEnabled<EnemyChildAttackLineage>(template, false);
        manager.SetComponentData(template, LocalTransform.Identity);
        manager.AddComponentData(template,new EnemyProjectileTargetPosition());manager.SetComponentEnabled<EnemyProjectileTargetPosition>(template,false);
        manager.AddComponent<EnemyProjectileHiddenAnchor>(template);manager.SetComponentEnabled<EnemyProjectileHiddenAnchor>(template,false);
        manager.AddComponentData(template, new EnemyProjectileCollisionState());
        manager.SetComponentData(template, new PostTransformMatrix { Value = float4x4.identity });
        RenderMeshUtility.AddComponents(template, manager, new RenderMeshDescription(ShadowCastingMode.Off, false),
            new RenderMeshArray(new[] { material }, new[] { mesh }), MaterialMeshInfo.FromRenderMeshArrayIndices(0, 0));
        manager.AddComponentData(template, new URPMaterialPropertyBaseColor { Value = new float4(1f) });
        // Reflected legs are presentation only: no projectile lifetime, collision or child scheduler.
        segmentTemplate = manager.CreateEntity(typeof(LocalTransform), typeof(PostTransformMatrix), typeof(Prefab));
        RenderMeshUtility.AddComponents(segmentTemplate, manager, new RenderMeshDescription(ShadowCastingMode.Off, false),
            new RenderMeshArray(new[] { material }, new[] { mesh }), MaterialMeshInfo.FromRenderMeshArrayIndices(0, 0));
        manager.AddComponentData(segmentTemplate, new URPMaterialPropertyBaseColor { Value = new float4(1f) });
    }

    public void Register(Entity entity, EnemyProjectileSpawnRequest request, float time, bool protectedByAnomaly = false)
    {
        if (boundsTime != time) { boundsCache.Clear(); boundsTime = time; }
        Vector3 direction = request.Direction; direction.z = 0f;
        direction = direction.sqrMagnitude > .00000001f ? direction.normalized : Vector3.down;
        Color colour = request.OverwritesBaseColour ? request.ProjectileColour : Color.white;
        EnemyProjectileCharacteristic characteristic = EnemyProjectileCharacteristic.Normal;
        if (request.LegacyPrefab != null && request.LegacyPrefab.TryGetComponent<EnemyProjectileAuthoring>(out var authoring))
        {
            characteristic = authoring.Characteristic;
            if (!request.OverwritesBaseColour && authoring.VisualRenderer != null) colour = authoring.VisualRenderer.color;
        }
        if (request.OverwritesCharacteristic) characteristic = request.Characteristic;
        if (characteristic == EnemyProjectileCharacteristic.Fragile) colour = EnemyProjectileCharacteristics.FragileColour;
        if (protectedByAnomaly && characteristic != EnemyProjectileCharacteristic.Indestructible)
            colour = EnemyProjectileCharacteristics.AnomalyProtectedColour;
        manager.SetComponentData(entity, new EnemyProjectileStaticData { Characteristic = characteristic,
            ProtectedByAnomaly = protectedByAnomaly ? (byte)1 : (byte)0,
            BaseDamage = (request.OverridesDamage ? request.Damage : request.Laser.Damage * request.DamageMultiplier), BaseLifetime = request.Laser.TotalDuration });
        manager.SetComponentData(entity, new EnemyProjectileDamage { Value = (request.OverridesDamage ? request.Damage : request.Laser.Damage * request.DamageMultiplier) });
        manager.SetComponentData(entity, new EnemyProjectileMovement { ForwardDirection = new float2(direction.x, direction.y) });
        var beam = new Beam { Entity = entity, Settings = request.Laser, Origin = request.LaserOrigin, Screen = request.ScreenBoundary,
            BaseSize = request.BaseSize, Position = request.Position, Direction = direction, ReleasedDirection = direction, Birth = time, Colour = colour, Activity = request.Laser.ActivitySequence.Sample(request.NumericSeedKey, request.Laser.LaserDuration) };
        ConfigureTiming(beam, time);
        if (beam.Settings.FollowLayoutRotation || beam.Activity != null || request.CompletionTracker?.TrackPatternLifetime == true)
        {
            beam.LayoutCompletion = request.CompletionTracker;
            beam.LayoutCompletion?.BeginChild();
        }
        if (beam.Activity != null || beam.CompleteRotation || beam.WarningDuration != beam.Settings.TelegraphDuration)
        {
            var data = manager.GetComponentData<EnemyProjectileStaticData>(entity);
            data.BaseLifetime = beam.ActiveStart + beam.ActiveDuration + beam.Settings.FadeOutDuration;
            manager.SetComponentData(entity, data);
        }
        beams.Add(beam); activeCount++;
        UpdateGeometry(beam, time, GetBounds(beam));
    }

    private void ConfigureTiming(Beam beam, float time)
    {
        beam.ActiveDuration = beam.Activity?.Duration ?? beam.Settings.LaserDuration;
        if (beam.Activity == null && beam.Settings.CompleteFullRotationBeforeEndingAttack
            && beam.Origin.TryGetRotationEnd(time, out float rotationEnd, out float remainingRotation)
            && remainingRotation > .00001f)
        {
            beam.CompleteRotation = true; beam.RotationEnd = rotationEnd;
            beam.RotationStart = beam.Origin.RotationTime(time); beam.ActiveDuration = remainingRotation;
        }
        beam.WarningDuration = beam.Settings.TelegraphDuration;
        beam.PreviewRate = beam.Origin.RotationRate;
        if (!float.IsFinite(beam.PreviewRate) || beam.PreviewRate <= 0f) beam.PreviewRate = 1f;
        beam.PreviewDuration = beam.CompleteRotation ? beam.ActiveDuration : beam.ActiveDuration * beam.PreviewRate;
        if (beam.Settings.EnableTelegraph && beam.Settings.PredictionMode == EnemyLaserPredictionMode.FullAnimation && beam.Settings.FollowLayoutRotation && beam.Origin.PreviewsRotation)
            beam.WarningDuration = beam.PreviewDuration / beam.PreviewRate;
        beam.AnimationBaseDuration = beam.WarningDuration;
        beam.AnimationDuration = beam.Settings.TelegraphAnimationDuration(beam.AnimationBaseDuration);
        beam.WarningDuration = beam.Settings.TelegraphWarningDuration(beam.AnimationBaseDuration);
        beam.ActiveStart = beam.Settings.ActivationDelay + beam.WarningDuration;
        if (beam.Settings.FollowLayoutRotation || beam.Activity != null)
        {
            var interval = beam.Origin.TrackLayout(time + beam.ActiveStart,
                beam.CompleteRotation ? float.PositiveInfinity : time + beam.ActiveStart + beam.ActiveDuration,
                beam.PredictionTicket != null);
            if (interval != null && beam.Settings.FollowLayoutRotation && beam.Settings.ActivitySequence.PauseRotationDuringInactivePhases)
                interval.RotationPhases = beam.Activity;
            if (beam.PredictionTicket != null) beam.PredictedInterval = interval;
            else beam.LayoutInterval = interval;
        }
    }

    public EnemyLaserPredictionTicket PredictScheduled(EnemyProjectileSpawnRequest request, float birth, int order)
    {
        if (request.Laser == null || !request.Laser.FutureStatePrediction) return null;
        var ticket = new EnemyLaserPredictionTicket { Order = order };
        var beam = new Beam { Settings = request.Laser, Origin = request.LaserOrigin, Screen = request.ScreenBoundary,
            Position = request.Position, Direction = request.Direction.normalized, ReleasedDirection = request.Direction.normalized,
            Birth = birth, BaseSize = request.BaseSize, PredictionTicket = ticket, Activity = request.Laser.ActivitySequence.Sample(request.NumericSeedKey, request.Laser.LaserDuration) };
        ConfigureTiming(beam, birth);
        beams.Add(beam);
        return ticket;
    }

    public void Tick(float time, Camera previewCamera = null)
    {
#if UNITY_EDITOR
        using var profileScope = WavePreviewProfiler.Measure(WavePreviewProfiler.Area.Laser);
#endif
        boundsCache.Clear();
        boundsTime = time;
        Entity registry = registries.IsEmptyIgnoreFilter ? Entity.Null : registries.GetSingletonEntity();
        bool upgrade = registry != Entity.Null
            && manager.GetComponentData<EnemyProjectileCollisionRegistryTag>(registry).UpgradeAbilityDestruction != 0;
        for (int i = beams.Count - 1; i >= 0; i--)
        {
            var beam = beams[i];
            if (beam.PredictionTicket != null)
            {
                if (beam.PredictionTicket.Cancelled || !beam.Origin.IsAlive(manager)) { RemoveBeam(i); continue; }
                var predictedBounds = GetBounds(beam, previewCamera);
                // The beam has not been released yet: even a fixed-origin beam will be born at
                // its emitter's then-current position. Use the current source as the allowed approximation.
                beam.Translation = beam.Origin.Translation(manager, predictedBounds);
                UpdatePrediction(beam, time, predictedBounds);
                continue;
            }
            if (!manager.Exists(beam.Entity)) { RemoveBeam(i); continue; }
            if (manager.GetComponentData<EnemyProjectileResolution>(beam.Entity).Kind != EnemyProjectileResolutionKind.None)
            { RemoveBeam(i); continue; }
            bool alive = beam.Origin.IsAlive(manager);
            if (!alive && (beam.Origin.CancelWithSource || !beam.Settings.SurviveSourceDestruction))
            {
                var state = manager.GetComponentData<EnemyLaserState>(beam.Entity); state.Cancelled = 1;
                state.Active = state.Telegraph = 0; state.Length = state.Width = 0;
                manager.SetComponentData(beam.Entity, state);
                SetVisual(beam.Entity, state, manager.GetComponentData<LocalTransform>(beam.Entity).Position.z, Color.clear);
                manager.SetComponentData(beam.Entity, new EnemyProjectileResolution { Kind = EnemyProjectileResolutionKind.Expired });
                RemoveBeam(i); continue;
            }
            if(EnemyProjectileTargetPositionUtility.IsHidden(manager,beam.Entity))
            { beam.RenderColour=Color.clear; HideVisualSegments(beam); continue; }
            Rect bounds = GetBounds(beam, previewCamera);
            if (alive && beam.Settings.FollowOrigin) beam.Translation = beam.Origin.Translation(manager, bounds);
            UpdateGeometry(beam, time, bounds);
            UpdatePrediction(beam, time, bounds);
            if (beam.CompleteRotation ? !float.IsNaN(beam.EndedAt) : time >= beam.Birth + beam.ActiveStart + beam.ActiveDuration)
            { beam.LayoutCompletion?.EndChild(); beam.LayoutCompletion = null; }
            if (registry != Entity.Null) Collide(beam, registry, time, upgrade);
            if (manager.GetComponentData<EnemyProjectileResolution>(beam.Entity).Kind != EnemyProjectileResolutionKind.None)
            { RemoveBeam(i); continue; }
            float remaining = beam.CompleteRotation
                ? float.IsNaN(beam.EndedAt) ? float.PositiveInfinity : beam.Settings.FadeOutDuration - (time - beam.EndedAt)
                : beam.ActiveStart + beam.ActiveDuration + beam.Settings.FadeOutDuration - Mathf.Max(0f, time - beam.Birth);
            manager.SetComponentData(beam.Entity, new EnemyProjectileRemainingLifetime { Value = remaining });
            if (remaining > .000001f || manager.IsComponentEnabled<EnemyChildAttackLifetimeHold>(beam.Entity)) continue;
            manager.SetComponentData(beam.Entity, new EnemyProjectileResolution
                { Kind = EnemyProjectileResolutionKind.Expired, LifetimeExpired = 1 });
            RemoveBeam(i);
        }
    }
    private Rect GetBounds(Beam beam, Camera camera = null)
    {
        camera = camera != null ? camera : beam.Origin.Camera != null ? beam.Origin.Camera : Camera.main;
        var key = (camera, beam.Position.z);
        if (boundsCache.TryGetValue(key, out var bounds)) return bounds;
        EnemyEmissionOriginSettings.TryGetGameplayBounds(camera, beam.Position.z, out bounds);
        boundsCache[key] = bounds;
        return bounds;
    }
    private void UpdateGeometry(Beam beam, float time, Rect bounds)
    {
#if UNITY_EDITOR
        using var profileScope = WavePreviewProfiler.Measure(WavePreviewProfiler.Area.LaserGeometry);
#endif
        float age = Mathf.Max(0f, time - beam.Birth);
        var settings = beam.Settings;
        bool warning = age >= settings.ActivationDelay && age < beam.ActiveStart;
        bool rotating = beam.CompleteRotation ? float.IsNaN(beam.EndedAt) : age < beam.ActiveStart + beam.ActiveDuration;
        if (settings.FollowLayoutRotation && rotating)
        {
            float previewDuration = warning && settings.PredictionMode == EnemyLaserPredictionMode.FullAnimation && beam.Origin.PreviewsRotation
                ? Mathf.Min(beam.PreviewDuration, Mathf.Max(0f, age - settings.ActivationDelay) * beam.PreviewRate * settings.AnimationSpeedMultiplier) : 0f;
            beam.Direction = beam.Origin.Direction(beam.ReleasedDirection, time, previewDuration,
                warning && settings.PredictionMode == EnemyLaserPredictionMode.FullAnimation ? settings.AnimationSpeedMultiplier : 1f, beam.AnimationBaseDuration * beam.PreviewRate,
                warning && settings.PredictionMode == EnemyLaserPredictionMode.FullAnimation && !settings.LegacyTelegraphTiming && !beam.Origin.PreviewsRotation
                    ? Mathf.Min(beam.AnimationBaseDuration, Mathf.Max(0f, age - settings.ActivationDelay) * settings.AnimationSpeedMultiplier) * beam.PreviewRate : -1f);
        }
        if (beam.CompleteRotation && float.IsNaN(beam.EndedAt) && age >= beam.ActiveStart
            && beam.Origin.RotationTime(time) + .00001f >= beam.RotationEnd)
        {
            beam.EndedAt = time;
            // Keep the last active interval until the owner commits its clock.
            // Cancellation would discard that final frame from ActiveDelta.
            if (beam.LayoutInterval != null) beam.LayoutInterval.End = time;
        }
        bool active = age >= beam.ActiveStart && (beam.CompleteRotation
            ? float.IsNaN(beam.EndedAt) : age < beam.ActiveStart + beam.ActiveDuration);
        float activityTime = age - beam.ActiveStart;
        if (beam.Activity != null) active &= beam.Activity.IsActive(activityTime);
        float warningAt = beam.ActiveStart;
        float warningBegin = settings.ActivationDelay;
        if (settings.EnableTelegraph && settings.PredictionMode == EnemyLaserPredictionMode.InitialPosition
            && !warning && beam.Activity != null
            && beam.Activity.TryGetUpcomingActiveStart(activityTime, settings.TelegraphDuration, out float nextOn))
        {
            warning = true;
            warningAt = beam.ActiveStart + nextOn;
            warningBegin = warningAt - settings.TelegraphDuration;
        }
        bool initialWarning = warning && settings.PredictionMode == EnemyLaserPredictionMode.InitialPosition;
        bool frozenPath = initialWarning && beam.InitialWarningAt == warningAt;
        var geometry = warning && !initialWarning ? settings.TelegraphGeometry : settings.Geometry;
        Vector3 start = beam.Position + beam.Translation + (Vector3)geometry.LaserOffset;
        if (initialWarning)
        {
            if (!frozenPath)
            {
                beam.InitialWarningAt = warningAt;
                float clock = beam.Origin.PredictRotationTime(time, beam.Birth + warningAt);
                beam.InitialWarningPosition = start;
                beam.InitialWarningDirection = settings.FollowLayoutRotation
                    ? beam.Origin.DirectionAtRotationTime(beam.ReleasedDirection, clock) : beam.ReleasedDirection;
                beam.InitialWarningNormalized = beam.CompleteRotation
                    ? Mathf.Clamp01((clock - beam.RotationStart) / Mathf.Max(.0001f, beam.ActiveDuration))
                    : Mathf.Clamp01((warningAt - beam.ActiveStart) / Mathf.Max(.0001f, beam.ActiveDuration));
                beam.TelegraphBaseLength = geometry.ResolveLength(start, beam.InitialWarningDirection, bounds);
            }
            start = beam.InitialWarningPosition;
            beam.Direction = beam.InitialWarningDirection;
        }
        if (warning && !beam.WarningStarted)
        { beam.WarningStarted = true; beam.TelegraphBaseLength = geometry.ResolveLength(start, beam.Direction, bounds); }
        if (!warning && active && settings.PredictionMode == EnemyLaserPredictionMode.InitialPosition
            && !float.IsNaN(beam.InitialWarningAt) && age >= beam.InitialWarningAt
            && beam.InitialAnchorAppliedAt != beam.InitialWarningAt)
        {
            start = beam.InitialWarningPosition;
            beam.Position = start - beam.Translation - (Vector3)geometry.LaserOffset;
            beam.ActiveBaseLength = geometry.ResolveLength(start, beam.Direction, bounds);
            beam.InitialAnchorAppliedAt = beam.InitialWarningAt;
        }
        if (age >= beam.ActiveStart && !beam.Activated)
        { beam.Activated = true; beam.ActiveBaseLength = geometry.ResolveLength(start, beam.Direction, bounds); }
        float normalized;
        if (initialWarning) normalized = beam.InitialWarningNormalized;
        else if (warning) normalized = Mathf.Clamp01((age - settings.ActivationDelay) / Mathf.Max(.0001f, beam.AnimationDuration));
        else if (beam.CompleteRotation)
            normalized = float.IsNaN(beam.EndedAt) ? Mathf.Clamp01((beam.Origin.RotationTime(time) - beam.RotationStart)
                / Mathf.Max(.0001f, beam.ActiveDuration)) : 1f;
        else normalized = (age - beam.ActiveStart) / Mathf.Max(.0001f, beam.ActiveDuration);
        float baseLength = geometry.ConstantLength || initialWarning ? warning ? beam.TelegraphBaseLength : beam.ActiveBaseLength
            : geometry.ResolveLength(start, beam.Direction, bounds);
        float length = geometry.LengthAt(baseLength, normalized) * beam.BaseSize, width = geometry.WidthAt(normalized) * beam.BaseSize;
        if (beam.BaseSize == 0f)
            manager.SetComponentData(beam.Entity, new EnemyProjectileResolution { Kind = EnemyProjectileResolutionKind.Expired });
        float alpha;
        Color colour;
        if (warning)
        {
            float elapsed = age - (initialWarning ? warningBegin : settings.ActivationDelay);
            if (initialWarning || settings.LegacyTelegraphTiming)
                alpha = Fade(elapsed, settings.TelegraphFadeIn) * Fade((initialWarning ? warningAt - age : beam.WarningDuration - elapsed), settings.TelegraphFadeOut);
            else
                // Finish fading at the transition to the attack, keeping the completed warning visible during Hold.
                alpha = Fade(Mathf.Min(elapsed * settings.AnimationSpeedMultiplier, beam.AnimationBaseDuration), settings.TelegraphFadeIn);
            colour = settings.TelegraphColor; colour.a *= settings.TelegraphOpacity;
        }
        else
        {
            float elapsed = age - beam.ActiveStart;
            float tail = elapsed <= beam.ActiveDuration ? 1f
                : Fade(beam.ActiveDuration + settings.FadeOutDuration - elapsed, settings.FadeOutDuration);
            if (beam.CompleteRotation)
                tail = float.IsNaN(beam.EndedAt) ? 1f : Fade(settings.FadeOutDuration - (time - beam.EndedAt), settings.FadeOutDuration);
            alpha = age < beam.ActiveStart ? 0f : Fade(elapsed, settings.FadeInDuration) * tail;
            if (beam.Activity != null && !beam.Activity.IsActive(activityTime)
                && (activityTime < beam.ActiveDuration || !beam.Activity.EndsActive)) alpha = 0f;
            colour = beam.Colour;
        }
        colour.a *= settings.FutureStatePrediction && warning ? 0f : alpha; beam.RenderColour = colour;
        var pathPortals = initialWarning
            ? PortalClock?.PredictPortals(bounds, beam.Birth + warningAt - time) ?? Portals : Portals;
        int portalGeneration = pathPortals.IsActive ? pathPortals.Generation : 0;
        if (!frozenPath || beam.PortalPathGeneration != portalGeneration)
        {
            EnemyLaserGeometryUtility.BuildPath(start, beam.Direction, length, width, bounds, beam.Screen,
                beam.Segments, settings.AutoLengthForBounces, pathPortals);
            beam.PortalPathGeneration = portalGeneration;
        }
        var first = beam.Segments[0];
        var previous = manager.GetComponentData<LocalTransform>(beam.Entity).Position;
        manager.SetComponentData(beam.Entity, new EnemyProjectilePreviousPosition { Value = previous.xy });
        var state = manager.GetComponentData<EnemyLaserState>(beam.Entity);
        state.Start = first.Start; state.Direction = first.Direction; state.Length = first.Length; state.Width = width;
        state.Active = active ? (byte)1 : (byte)0; state.Telegraph = warning ? (byte)1 : (byte)0;
        manager.SetComponentData(beam.Entity, state);
        SetVisual(beam.Entity, first, start.z, colour);
        int extra = beam.Segments.Count - 1;
        while (beam.VisualSegments.Count < extra) beam.VisualSegments.Add(manager.Instantiate(segmentTemplate));
        // Keep spare entities invisible for animated paths. Reuse them on the next frame.
        for (int i = 0; i < beam.VisualSegments.Count; i++)
        {
            if (i < extra) SetVisual(beam.VisualSegments[i], beam.Segments[i + 1], start.z, colour);
            else manager.SetComponentData(beam.VisualSegments[i], new PostTransformMatrix { Value = float4x4.Scale(float3.zero) });
        }
    }

    private void UpdatePrediction(Beam beam, float time, Rect bounds)
    {
        beam.PredictionSegments.Clear();
        beam.PredictionColour = Color.clear;
        var settings = beam.Settings;
        if (settings.FutureStatePrediction && (time >= beam.Birth + settings.ActivationDelay || beam.PredictionTicket != null))
        {
            float future = time + settings.PredictionOffset;
            float activeStart = beam.Birth + beam.ActiveStart;
            bool initial = future < activeStart && beam.PredictionTicket == null && time < activeStart;
            float clock = beam.Origin.PredictRotationTime(time, future);
            bool exists = future >= activeStart && (beam.CompleteRotation
                ? float.IsNaN(beam.EndedAt) && clock + .00001f < beam.RotationEnd
                : future < activeStart + beam.ActiveDuration);
            if (beam.Activity != null && !settings.ShowDuringInactivePhases) exists &= beam.Activity.IsActive(future - activeStart);
            if (initial || exists)
            {
                Vector3 direction = beam.ReleasedDirection;
                if (settings.FollowLayoutRotation)
                    direction = beam.Origin.DirectionAtRotationTime(direction, initial && !settings.ShowDuringInactivePhases ? beam.Origin.RotationTime(time) : clock);
                else if (beam.PredictionTicket != null)
                    direction = beam.Origin.DirectionAtRotationTime(direction, beam.Origin.PredictRotationTime(time, beam.Birth));
                var geometry = settings.Geometry;
                Vector3 position = beam.PredictionTicket != null ? beam.Origin.PredictEmissionPosition(beam.Position, time, beam.Birth) : beam.Position;
                Vector3 start = position + beam.Translation + (Vector3)geometry.LaserOffset;
                float rotationStart = beam.PredictionTicket != null ? beam.Origin.PredictRotationTime(time, beam.Birth) : beam.RotationStart;
                float rotationDuration = beam.PredictionTicket != null ? Mathf.Max(.0001f, beam.RotationEnd - rotationStart) : beam.ActiveDuration;
                float normalized = initial ? 0f : beam.CompleteRotation
                    ? Mathf.Clamp01((clock - rotationStart) / Mathf.Max(.0001f, rotationDuration))
                    : Mathf.Clamp01((future - activeStart) / Mathf.Max(.0001f, beam.ActiveDuration));
                // Use the active geometry, not an independent warning shape.
                float baseLength = geometry.ResolveLength(start, direction, bounds);
                if (geometry.ConstantLength && !settings.AutoLengthForBounces)
                {
                    Vector3 releaseDirection = settings.FollowLayoutRotation
                        ? beam.Origin.DirectionAtRotationTime(beam.ReleasedDirection, beam.Origin.PredictRotationTime(time, activeStart)) : beam.ReleasedDirection;
                    baseLength = beam.Activated ? beam.ActiveBaseLength : geometry.ResolveLength(start, releaseDirection, bounds);
                }
                float length = geometry.LengthAt(baseLength, normalized) * beam.BaseSize;
                float width = geometry.WidthAt(normalized) * beam.BaseSize;
                EnemyLaserGeometryUtility.BuildPath(start, direction, length, width, bounds, beam.Screen,
                    beam.PredictionSegments, settings.AutoLengthForBounces,
                    PortalClock?.PredictPortals(bounds, future - time) ?? Portals);
                beam.PredictionColour = settings.TelegraphColor;
                beam.PredictionColour.a *= settings.TelegraphOpacity;
            }
        }
        while (beam.PredictionVisuals.Count < beam.PredictionSegments.Count)
            beam.PredictionVisuals.Add(manager.Instantiate(segmentTemplate));
        for (int i = 0; i < beam.PredictionVisuals.Count; i++)
            if (i < beam.PredictionSegments.Count)
                SetVisual(beam.PredictionVisuals[i], beam.PredictionSegments[i], beam.Position.z, beam.PredictionColour);
            else manager.SetComponentData(beam.PredictionVisuals[i], new PostTransformMatrix { Value = float4x4.Scale(float3.zero) });
    }

    private void SetVisual(Entity entity, EnemyLaserState segment, float z, Color colour)
    {
        var rotation = quaternion.RotateZ(math.atan2(segment.Direction.y, segment.Direction.x) - math.PI * .5f);
        manager.SetComponentData(entity, LocalTransform.FromPositionRotationScale(new float3(segment.Start, z), rotation, 1f));
        manager.SetComponentData(entity, new PostTransformMatrix { Value = float4x4.Scale(new float3(segment.Width, segment.Length, 1f)) });
        manager.SetComponentData(entity, new URPMaterialPropertyBaseColor { Value = EnemyProjectileCharacteristics.ToRenderColour(colour) });
    }

    private void HideVisualSegments(Beam beam)
    {
        beam.PredictionColour = Color.clear;
        for (int i = 0; i < beam.PredictionVisuals.Count; i++)
            if (manager.Exists(beam.PredictionVisuals[i]))
                manager.SetComponentData(beam.PredictionVisuals[i], new PostTransformMatrix { Value = float4x4.Scale(float3.zero) });
        for (int i = 0; i < beam.VisualSegments.Count; i++)
            if (manager.Exists(beam.VisualSegments[i]))
                manager.SetComponentData(beam.VisualSegments[i], new PostTransformMatrix { Value = float4x4.Scale(float3.zero) });
    }

    private void RemoveBeam(int index)
    {
        beams[index].LayoutCompletion?.EndChild(); beams[index].LayoutCompletion = null;
        if (beams[index].LayoutInterval != null && float.IsNaN(beams[index].EndedAt))
            beams[index].LayoutInterval.Cancelled = true;
        var beam = beams[index];
        if (beam.PredictionTicket == null) activeCount--;
        if (beam.PredictedInterval != null) beam.PredictedInterval.Cancelled = true;
        for (int i = 0; i < beam.PredictionVisuals.Count; i++)
            if (manager.Exists(beam.PredictionVisuals[i])) manager.DestroyEntity(beam.PredictionVisuals[i]);
        for (int i = 0; i < beam.VisualSegments.Count; i++)
            if (manager.Exists(beam.VisualSegments[i])) manager.DestroyEntity(beam.VisualSegments[i]);
        beams.RemoveAt(index);
    }
    private static float Fade(float elapsed, float duration) => duration <= 0f ? elapsed >= 0f ? 1f : 0f : Mathf.Clamp01(elapsed / duration);

    private void Collide(Beam beam, Entity registry, float time, bool upgrade)
    {
        bool collisionDisabled = manager.GetComponentData<EnemyProjectileCollisionState>(beam.Entity).Disabled != 0;
        var state = manager.GetComponentData<EnemyLaserState>(beam.Entity);
        if (state.Active == 0) { beam.Contacts.Clear(); return; }
        var targets = manager.GetBuffer<EnemyProjectileCollisionTarget>(registry, true);
        var projectile = manager.GetComponentData<EnemyProjectileStaticData>(beam.Entity);
        for (int i = 0; i < targets.Length; i++)
        {
            var target = targets[i];
            if (collisionDisabled || target.Kind != EnemyProjectileCollisionTargetKind.Interceptor
                || !projectile.CanBeDestroyedByAbility(target.DestructionPolicy, upgrade)
                || !EnemyLaserGeometryUtility.Hits(beam.Segments, target)) continue;
            manager.SetComponentData(beam.Entity, new EnemyProjectileResolution
                { Kind = EnemyProjectileResolutionKind.Intercepted, TargetId = target.TargetId });
            return;
        }
        if (manager.HasBuffer<EnemyProjectilePurgeField>(registry))
        {
            var fields = manager.GetBuffer<EnemyProjectilePurgeField>(registry, true);
            for (int i = 0; i < fields.Length; i++)
            {
                var field = fields[i];
                if (field.Radius <= 0f || field.SystemCleanup == 0 && !projectile.CanBeDestroyedByAbility(field.DestructionPolicy, upgrade)) continue;
                var target = new EnemyProjectileCollisionTarget { IsCircle = 1, Center = field.Center,
                    PreviousCenter = field.Center, Radius = field.Radius };
                if (!EnemyLaserGeometryUtility.Hits(beam.Segments, target)) continue;
                manager.SetComponentData(beam.Entity, new EnemyProjectileResolution
                {
                    Kind = EnemyProjectileResolutionKind.Expired,
                    DestroyedByPlayer = field.SystemCleanup == 0 ? (byte)1 : (byte)0
                });
                return;
            }
        }
        if (collisionDisabled) return;
        beam.CurrentContacts.Clear();
        bool isPeriodic = projectile.Characteristic != EnemyProjectileCharacteristic.Indestructible
            && beam.Settings.DamageMode == EnemyLaserDamageMode.Periodic;
        bool periodicDue = time + .000001f >= beam.NextDamage;
        bool damaged = false;
        for (int i = 0; i < targets.Length; i++)
        {
            var target = targets[i];
            if (target.Kind != EnemyProjectileCollisionTargetKind.PlayerShip || !EnemyLaserGeometryUtility.Hits(beam.Segments, target)) continue;
            if (!beam.CurrentContacts.Add(target.TargetId)) continue;
            bool hit = isPeriodic ? periodicDue : !beam.Contacts.Contains(target.TargetId);
            if (!hit) continue;
            state.HitPlayer = 1;
            if (manager.HasBuffer<EnemyProjectileResolutionEvent>(registry))
                manager.GetBuffer<EnemyProjectileResolutionEvent>(registry).Add(new EnemyProjectileResolutionEvent
                { TargetId = target.TargetId, Kind = EnemyProjectileResolutionKind.HitPlayer,
                    Damage = manager.GetComponentData<EnemyProjectileDamage>(beam.Entity).Value,
                    UseConfiguredDamage = 1, IsPeriodic = (byte)(isPeriodic ? 1 : 0) });
            damaged = true;
        }
        beam.Contacts.Clear();
        foreach (int id in beam.CurrentContacts) beam.Contacts.Add(id);
        if (damaged) beam.NextDamage = time + beam.Settings.DamageInterval;
        manager.SetComponentData(beam.Entity, state);
    }

    // Editor preview uses one shared material/property block; animated alpha cannot grow a material cache.
    public void DrawPreview(Camera camera)
    {
        for (int i = 0; i < beams.Count; i++)
        {
            var beam = beams[i];
            if (beam.PredictionTicket == null && (!manager.Exists(beam.Entity)
                || EnemyProjectileTargetPositionUtility.IsHidden(manager, beam.Entity))) continue;
            DrawSegments(beam.Segments, beam.RenderColour, beam.Position.z, camera);
            DrawSegments(beam.PredictionSegments, beam.PredictionColour, beam.Position.z, camera);
        }
    }
    private void DrawSegments(List<EnemyLaserState> segments, Color colour, float z, Camera camera)
    {
        if (colour.a <= 0f) return;
        properties.SetColor("_BaseColor", colour);
        for (int j = 0; j < segments.Count; j++)
        {
            var segment = segments[j];
            var rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(segment.Direction.y, segment.Direction.x) * Mathf.Rad2Deg - 90f);
            var matrix = Matrix4x4.TRS(new Vector3(segment.Start.x, segment.Start.y, z), rotation,
                new Vector3(segment.Width, segment.Length, 1f));
            Graphics.DrawMesh(mesh, matrix, material, 0, camera, 0, properties, ShadowCastingMode.Off, false);
        }
    }
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (world.IsCreated)
        {
            for (int i = beams.Count - 1; i >= 0; i--)
            {
                if (manager.Exists(beams[i].Entity)) manager.DestroyEntity(beams[i].Entity);
                RemoveBeam(i);
            }
            registries.Dispose();
            if (manager.Exists(template)) manager.DestroyEntity(template);
            if (manager.Exists(segmentTemplate)) manager.DestroyEntity(segmentTemplate);
        }
        beams.Clear();
        Destroy(mesh); Destroy(material);
    }
    private static void Destroy(UnityEngine.Object obj)
    {
#if UNITY_EDITOR
        if (!Application.isPlaying) { UnityEngine.Object.DestroyImmediate(obj); return; }
#endif
        UnityEngine.Object.Destroy(obj);
    }
}

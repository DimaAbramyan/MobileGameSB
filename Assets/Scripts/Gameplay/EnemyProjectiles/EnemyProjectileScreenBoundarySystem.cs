using Unity.Entities;
using Unity.Burst;
using Unity.Collections;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

public struct EnemyProjectileScreenState : IComponentData
{
    public float AnomalyBounceSpeed;
    public EnemyProjectileScreenSettings Settings;
    public float2 Previous;
    public byte Entered;
    public int CompletedBounces;
    // Contact times within the current movement step: Left, Right, Bottom, Top.
    // Native snapshot data also preserves the path needed by boundary triggers.
    public float4 BounceContacts;
    public float2 BounceFrom, BounceTo, BounceMin, BounceMax;
    public float BounceZ;
}

// Independent of lifetime holds: a boundary child may wait for a later selected edge,
// including outside the viewport, without suppressing its normal lifetime.
public struct EnemyChildAttackScreenHold : IComponentData, IEnableableComponent { }

[UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
[UpdateAfter(typeof(EnemyChildAttackSystem))]
[UpdateBefore(typeof(ProjectileCleanupSystem))]
public partial class EnemyProjectileScreenBoundarySystem : SystemBase
{
    private Camera previewCamera;
    public void UpdatePreview(Camera camera)
    {
        previewCamera = camera;
        try { Update(); }
        finally { previewCamera = null; }
    }

    private NativeParallelHashMap<float, ProjectedBounds> projectedBounds;
    private NativeList<float> depths;
    private bool extendedScalarComparisons;

    protected override void OnCreate()
    {
        RequireForUpdate<EnemyProjectileScreenState>();
        extendedScalarComparisons=UsesExtendedScalarArithmetic(3.525f,3.375f,.15f);
        projectedBounds = new NativeParallelHashMap<float, ProjectedBounds>(64, Allocator.Persistent);
        depths = new NativeList<float>(64, Allocator.Persistent);
    }
    protected override void OnDestroy()
    {
        if (projectedBounds.IsCreated) projectedBounds.Dispose();
        if (depths.IsCreated) depths.Dispose();
    }
    protected override void OnUpdate()
    {
        var camera = previewCamera != null ? previewCamera : Camera.main;
        if (camera == null || camera.pixelWidth <= 0 || camera.pixelHeight <= 0) return;
        // Capacity follows the live high-water mark, never grows once per frame at a steady load.
        int count = SystemAPI.QueryBuilder().WithAll<EnemyProjectileScreenState, LocalTransform,
            EnemyProjectileStaticData, EnemyProjectileResolution>().WithNone<EnemyProjectileHiddenAnchor>().Build().CalculateEntityCount();
        int capacity = (int)math.ceilpow2((uint)math.max(1, count));
        if (projectedBounds.Capacity < capacity) projectedBounds.Capacity = capacity;
        if (depths.Capacity < capacity) depths.Capacity = capacity;
        projectedBounds.Clear(); depths.Clear();
        new GatherDepthsJob { Bounds=projectedBounds, Depths=depths }.Run();
        // Retain the exact Camera/Plane/Rect arithmetic, including Rect.xMax/yMax rounding.
        // Recomputing projection inside Burst changes ULP-sensitive edge decisions.
        for (int i=0; i<depths.Length; i++)
        {
            float z=depths[i];
            bool valid=EnemyEmissionOriginSettings.TryGetGameplayBounds(camera,z,out Rect bounds);
            projectedBounds[z]=new ProjectedBounds { Available=(byte)(valid?1:0),
                Value=new float4(bounds.xMin,bounds.yMin,bounds.xMax,bounds.yMax) };
        }
        new BoundaryJob
        {
            ProjectedBounds=projectedBounds,
            ExtendedScalarComparisons=extendedScalarComparisons,
            holds=SystemAPI.GetComponentLookup<EnemyChildAttackScreenHold>(true),
            composites=SystemAPI.GetComponentLookup<EnemyCompositeBounds>(true),
            bouncing=SystemAPI.GetComponentLookup<EnemyProjectileBounceEnabled>(true)
        }.Run();
    }
    // Mono may retain double intermediates for float expressions. IL2CPP normally rounds them.
    // Probe once rather than moving an edge by one ULP on either backend.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static bool UsesExtendedScalarArithmetic(float current,float edge,float offset) => current > edge+offset;

    private struct ProjectedBounds { public float4 Value; public byte Available; }
    [BurstCompile(FloatMode=FloatMode.Strict)]
    [WithNone(typeof(EnemyProjectileHiddenAnchor))]
    private partial struct GatherDepthsJob : IJobEntity
    {
        public NativeParallelHashMap<float, ProjectedBounds> Bounds;
        public NativeList<float> Depths;
        public void Execute(in EnemyProjectileScreenState screen, in LocalTransform pose,
            in EnemyProjectileStaticData data, in EnemyProjectileResolution resolution)
        {
            if (!screen.Settings.DestroyOutsideScreen || resolution.Kind != EnemyProjectileResolutionKind.None
                || !math.isfinite(pose.Position.z)) return;
            if (Bounds.TryAdd(pose.Position.z,default)) Depths.Add(pose.Position.z);
        }
    }
    [BurstCompile(FloatMode=FloatMode.Strict)]
    [WithNone(typeof(EnemyProjectileHiddenAnchor))]
    private partial struct BoundaryJob : IJobEntity
    {
        [ReadOnly] public NativeParallelHashMap<float, ProjectedBounds> ProjectedBounds;
        public bool ExtendedScalarComparisons;
        [ReadOnly] public ComponentLookup<EnemyChildAttackScreenHold> holds;
        [ReadOnly] public ComponentLookup<EnemyCompositeBounds> composites;
        [ReadOnly] public ComponentLookup<EnemyProjectileBounceEnabled> bouncing;
        public void Execute(Entity entity, ref EnemyProjectileScreenState screen, in LocalTransform pose,
            in EnemyProjectileStaticData data, ref EnemyProjectileResolution resolution)
        {
            if (!screen.Settings.DestroyOutsideScreen || resolution.Kind != EnemyProjectileResolutionKind.None) return;
            float3 position = pose.Position;
            if (!ProjectedBounds.TryGetValue(position.z, out var snapshot) || snapshot.Available == 0) return;
            float4 bounds = snapshot.Value;
            float2 current = position.xy;
            float2 entryMin = new float2(bounds.x,bounds.y), entryMax = new float2(bounds.z,bounds.w);
            bool composite = composites.HasComponent(entity);
            if(composite)
            {
                var body=composites[entity];
                entryMin -= body.Max-current; entryMax -= body.Min-current;
            }
            if (screen.Entered == 0 && ProjectileInterceptorSystem.IntersectsExpandedBounds(
                screen.Previous, current, entryMin, entryMax, 0f))
                screen.Entered = 1;
            screen.Previous = current;
            if (screen.Entered == 0 || holds.HasComponent(entity) && holds.IsComponentEnabled(entity)) return;
            float offset = screen.Settings.OffsetMode == EnemyProjectileBoundaryOffsetMode.Custom
                ? screen.Settings.BoundaryOffset : math.abs(data.Radius * pose.Scale);
            float2 bodyMin=current,bodyMax=current;
            if(composite)
            {
                var body=composites[entity];
                bool custom=screen.Settings.OffsetMode==EnemyProjectileBoundaryOffsetMode.Custom;
                bodyMin=custom?body.CenterMin:body.Min; bodyMax=custom?body.CenterMax:body.Max;
                if(!custom)offset=0;
            }
            var bounce = screen.Settings.BounceOnScreenBounds && screen.Settings.CanBounce(screen.CompletedBounces)
                && bouncing.HasComponent(entity) && bouncing.IsComponentEnabled(entity)
                ? screen.Settings.BounceEdges : EnemyChildAttackBoundaries.None;
            bool outside;
            if (ExtendedScalarComparisons)
                outside=(bounce & EnemyChildAttackBoundaries.Left) == 0 && (double)bodyMax.x < (double)bounds.x-offset
                    || (bounce & EnemyChildAttackBoundaries.Right) == 0 && (double)bodyMin.x > (double)bounds.z+offset
                    || (bounce & EnemyChildAttackBoundaries.Bottom) == 0 && (double)bodyMax.y < (double)bounds.y-offset
                    || (bounce & EnemyChildAttackBoundaries.Top) == 0 && (double)bodyMin.y > (double)bounds.w+offset;
            else
                outside=(bounce & EnemyChildAttackBoundaries.Left) == 0 && bodyMax.x < bounds.x-offset
                    || (bounce & EnemyChildAttackBoundaries.Right) == 0 && bodyMin.x > bounds.z+offset
                    || (bounce & EnemyChildAttackBoundaries.Bottom) == 0 && bodyMax.y < bounds.y-offset
                    || (bounce & EnemyChildAttackBoundaries.Top) == 0 && bodyMin.y > bounds.w+offset;
            if (outside) resolution = new EnemyProjectileResolution { Kind = EnemyProjectileResolutionKind.Expired };
        }
    }
}

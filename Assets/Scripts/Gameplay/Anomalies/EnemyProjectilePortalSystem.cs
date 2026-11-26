using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

[BurstCompile]
[UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
[UpdateAfter(typeof(ProjectileMovementSystem))]
[UpdateBefore(typeof(EnemyProjectileScreenBounceSystem))]
[UpdateBefore(typeof(ProjectileInterceptorSystem))]
[UpdateBefore(typeof(ProjectilePlayerCollisionSystem))]
public partial struct EnemyProjectilePortalSystem : ISystem
{
    public void OnCreate(ref SystemState state) => state.RequireForUpdate<SpatialPortalPair>();

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        if (!SystemAPI.TryGetSingleton<SpatialPortalPair>(out var pair) || !pair.IsActive) return;
        var bursts = SystemAPI.GetComponentLookup<EnemyProjectileBurstAtPoint>();
        var bounceEnabled = SystemAPI.GetComponentLookup<EnemyProjectileBounceEnabled>(true);
        var screens = SystemAPI.GetComponentLookup<EnemyProjectileScreenState>();
        foreach (var (pose, previous, movement, data, resolution, entity) in
            SystemAPI.Query<RefRW<LocalTransform>, RefRW<EnemyProjectilePreviousPosition>,
                RefRW<EnemyProjectileMovement>, RefRO<EnemyProjectileStaticData>, RefRO<EnemyProjectileResolution>>()
                .WithNone<EnemyLaserState, EnemyProjectileHiddenAnchor, EnemyCompositeCenter>()
                .WithNone<EnemyCompositePart>()
                .WithEntityAccess())
        {
            if (data.ValueRO.ExcludeFromPortals != 0 || resolution.ValueRO.Kind != EnemyProjectileResolutionKind.None)
                continue;
            if (screens.HasComponent(entity) && bounceEnabled.HasComponent(entity) && bounceEnabled.IsComponentEnabled(entity))
            {
                var screen = screens[entity];
                if (screen.AnomalyBounceSpeed > 0f && screen.Settings.CanBounce(screen.CompletedBounces)) continue;
            }
            float2 from = previous.ValueRO.Value, to = pose.ValueRO.Position.xy;
            if (!SpatialPortalGeometry.TryMove(pair, from, to,
                    out float fraction, out float2 entry, out float2 exit, out float2 destination)) continue;
            previous.ValueRW.PortalEntry = new SpatialPortalEntrySweep
                { Exists = true, Start = from, End = entry, Fraction = fraction };
            previous.ValueRW.Value = exit;
            pose.ValueRW.Position.xy = destination;
            float2 translation = destination - to;
            if (movement.ValueRO.Pattern == EnemyProjectileMovementPattern.Orbit)
                movement.ValueRW.OrbitCenter += translation;
            if (movement.ValueRO.Pattern == EnemyProjectileMovementPattern.TargetPoint)
                movement.ValueRW.TargetPoint += translation;
            if (bursts.HasComponent(entity))
            {
                var burst = bursts[entity];
                burst.TargetPosition += translation;
                bursts[entity] = burst;
            }
            if (screens.HasComponent(entity))
            {
                var screen = screens[entity];
                screen.Previous = exit;
                screen.Entered = 1;
                screens[entity] = screen;
            }
        }
    }
}

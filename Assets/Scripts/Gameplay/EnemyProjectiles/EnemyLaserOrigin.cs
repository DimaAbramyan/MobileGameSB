using Unity.Entities;
using Unity.Transforms;
using UnityEngine;

// A release-time binding with independent translation and layout rotation.
// Captured/random offsets and the layout displacement remain the values of the original shot.
public readonly struct EnemyLaserOrigin
{
    private readonly Transform source, player;
    private readonly Enemy enemy;
    private readonly IEnemyAttackAimTarget target;
    private readonly Entity entity;
    private readonly Vector3 sourceAtRelease, playerAtRelease;
    private readonly EnemyEmissionOriginSource x, y;
    private readonly bool boundaryX, boundaryY, upperX, upperY, hasSource, freezeTranslation;
    public readonly bool CancelWithSource;
    private readonly Rect boundsAtRelease;
    public readonly Camera Camera;
    private readonly IEnemyLayoutRotationSource layout;
    private readonly EnemyShootingSettings shooting;
    private readonly float layoutAtRelease, layoutTimeAtRelease;
    private readonly Vector3? emissionCenter, emissionPosition;
    public EnemyLayoutLaserActivity.Interval TrackLayout(float start, float end, bool predictionOnly = false)
        => layout?.LayoutLasers.Register(start, end, predictionOnly);
    public bool PreviewsRotation => layout != null && shooting != null && shooting.Rotates && layout.RotateOnlyDuringAttack;
    public float RotationRate => layout?.LayoutRotationRate ?? 1f;
    public float RotationTime(float time) => layout?.LayoutRotationTime(time) ?? 0f;
    // Read the existing clock and scheduled activity; never tick or mutate the owner.
    public float PredictRotationTime(float now, float future)
    {
        float current = RotationTime(now);
        if (layout == null || future <= now) return current;
        float elapsed = layout.RotateOnlyDuringAttack
            ? layout.LayoutLasers.ActiveDelta(now, future, true) : future - now;
        return current + elapsed * Mathf.Max(0f, layout.LayoutPredictionRate);
    }
    public Vector3 DirectionAtRotationTime(Vector3 released, float clock)
        => shooting == null ? released : Quaternion.Euler(0, 0, shooting.EvaluateLayoutAngle(clock) - layoutAtRelease) * released;
    public Vector3 PredictEmissionPosition(Vector3 releasedPosition, float now, float birth)
    {
        if (!emissionCenter.HasValue || !emissionPosition.HasValue || shooting == null || !shooting.Rotates) return releasedPosition;
        float angle = shooting.EvaluateLayoutAngle(PredictRotationTime(now, birth)) - layoutAtRelease;
        return emissionCenter.Value + Quaternion.Euler(0, 0, angle) * (emissionPosition.Value - emissionCenter.Value)
            + releasedPosition - emissionPosition.Value;
    }
    public bool TryGetRotationEnd(float time, out float end, out float remaining)
    {
        end = remaining = 0f;
        if (layout == null || shooting == null || !shooting.Rotates || !shooting.Laser.FollowLayoutRotation
            || !shooting.Rotation.TryGetFiniteDuration(out end)) return false;
        remaining = Mathf.Max(0f, end - RotationTime(time));
        return true;
    }
    public Vector3 Direction(Vector3 released, float time, float previewDuration = 0f, float previewSpeed = 1f, float previewLimit = float.PositiveInfinity, float previewElapsed = -1f)
    {
        if (layout == null || shooting == null) return released;
        float rotationTime = layout.LayoutRotationTime(time);
        // Project the active sweep for the warning only. Never advance/reset the
        // source clock: the active beam must start from its real current angle.
        if (layout.RotateOnlyDuringAttack) rotationTime += previewDuration;
        else if (previewElapsed >= 0f) rotationTime = layoutTimeAtRelease + previewElapsed;
        else if (previewSpeed != 1f)
            rotationTime = layoutTimeAtRelease + Mathf.Min(previewLimit,
                Mathf.Max(0f, rotationTime - layoutTimeAtRelease) * previewSpeed);
        return DirectionAtRotationTime(released, rotationTime);
    }

    public EnemyLaserOrigin(Transform source, Vector3 sourcePosition, EnemyEmissionOriginSettings settings,
        Camera camera = null, IEnemyAttackAimTarget target = null, Transform player = null, Entity entity = default,
        bool freezeTranslation = false, bool cancelWithSource = false,
        IEnemyLayoutRotationSource layout = null, EnemyShootingSettings shooting = null, float layoutTime = 0f, Vector3? emissionCenter = null, Vector3? emissionPosition = null)
    {
        this.emissionCenter = emissionCenter; this.emissionPosition = emissionPosition;
        this.layout = layout; this.shooting = shooting; layoutTimeAtRelease = layoutTime;
        layoutAtRelease = shooting != null ? shooting.EvaluateLayoutAngle(layoutTime) : 0f;
        this.freezeTranslation = freezeTranslation;
        this.source = source; this.player = player; this.target = target; this.entity = entity;
        enemy = source != null ? source.GetComponentInParent<Enemy>() : null;
        // Capture ownership now: Unity's destroyed-object null semantics must not
        // turn an enemy-owned beam into an independent beam after destruction.
        CancelWithSource = cancelWithSource || enemy != null;
        hasSource = source != null || entity != Entity.Null;
        sourceAtRelease = sourcePosition;
        playerAtRelease = player != null ? player.position : target != null ? target.AttackTargetPosition : sourcePosition;
        x = settings?.X.Source ?? EnemyEmissionOriginSource.Enemy; y = settings?.Y.Source ?? EnemyEmissionOriginSource.Enemy;
        boundaryX = settings?.X.RequiresBounds ?? false; boundaryY = settings?.Y.RequiresBounds ?? false;
        upperX = settings?.X.UsesUpperBoundary ?? false; upperY = settings?.Y.UsesUpperBoundary ?? false;
        Camera = camera != null ? camera : UnityEngine.Camera.main;
        EnemyEmissionOriginSettings.TryGetGameplayBounds(Camera, sourcePosition.z, out boundsAtRelease);
    }
    public bool IsAlive(EntityManager manager) => !hasSource || (entity != Entity.Null
        ? manager.Exists(entity) && (!manager.HasComponent<EnemyProjectileResolution>(entity)
            || manager.GetComponentData<EnemyProjectileResolution>(entity).Kind == EnemyProjectileResolutionKind.None)
        : source != null && source.gameObject.activeInHierarchy && (enemy == null || !enemy.isDead));

    public Vector3 Translation(EntityManager manager, Rect bounds)
    {
        if (freezeTranslation) return Vector3.zero;
        Vector3 current = sourceAtRelease;
        if (entity != Entity.Null && manager.Exists(entity) && manager.HasComponent<LocalTransform>(entity))
        {
            var p = manager.GetComponentData<LocalTransform>(entity).Position; current = new Vector3(p.x, p.y, p.z);
        }
        else if (source != null) current = source.position;
        Vector3 targetPosition = player != null ? player.position : TargetAlive() ? target.AttackTargetPosition : playerAtRelease;
        Vector3 delta = current - sourceAtRelease, targetDelta = targetPosition - playerAtRelease;
        return new Vector3(Axis(x, delta.x, targetDelta.x, boundaryX,
                upperX ? bounds.xMax - boundsAtRelease.xMax : bounds.xMin - boundsAtRelease.xMin),
            Axis(y, delta.y, targetDelta.y, boundaryY,
                upperY ? bounds.yMax - boundsAtRelease.yMax : bounds.yMin - boundsAtRelease.yMin), delta.z);
    }
    private bool TargetAlive() => target != null && (!(target is Object obj) || obj != null);
    private static float Axis(EnemyEmissionOriginSource mode, float enemyDelta, float playerDelta, bool boundary, float boundaryDelta)
        => mode == EnemyEmissionOriginSource.Enemy ? enemyDelta : mode == EnemyEmissionOriginSource.Player ? playerDelta : boundary ? boundaryDelta : 0f;
}

using System.Collections.Generic;
using UnityEngine;
using Zenject;

public abstract class ContinuousBeamWeapon : Weapon
{
    private const int InitialRaycastBufferSize = 16;
    private const int MaximumRaycastBufferSize = 128;

    [Header("Beam Visual")]
    [SerializeField] private LineRenderer beamRenderer;
    [SerializeField] private Material beamMaterial;
    [SerializeField] private Color beamColor = new(1f, 0.25f, 0.05f, 0.9f);
    [SerializeField, Min(0.01f)] private float beamWidth = 0.16f;
    [SerializeField] private int beamSortingOrder = 4;

    [Header("Beam Collision")]
    [SerializeField, Tooltip(
        "The projectile layer whose Physics 2D collision rules this beam follows.")]
    private LayerMask projectileCollisionLayer;

    private RaycastHit2D[] raycastHits =
        new RaycastHit2D[InitialRaycastBufferSize];
    [InjectOptional] private PlayerProjectileCollisionRegistry projectileRegistry;
    private readonly List<EnemyLaserState> beamPath = new();
    private readonly List<LineRenderer> extraRenderers = new();
    private Enemy beamTarget, leftTarget, rightTarget;
    private int projectileCollisionLayerIndex = -1;
    private float visualAlpha = 1f;

    /// <summary>
    /// Changes only the beam's visual opacity. Beam targeting and damage keep
    /// running independently of this value.
    /// </summary>
    public void SetBeamVisualAlpha(float alpha)
    {
        visualAlpha = Mathf.Clamp01(alpha);
        ApplyBeamColor();
    }

    protected override void Awake()
    {
        base.Awake();
        projectileCollisionLayerIndex = GetLayerIndex(projectileCollisionLayer);
        EnsureBeamRenderer();
    }

    protected virtual void Update()
    {
        if (!IsAbleToShoot)
        {
            SetBeamVisible(false);
            return;
        }

        if (Time.timeScale <= 0f)
            return;

        if (!TryGetBeamBlockingLayers(out LayerMask blockingLayers)
            || GetBeamTransform() == null)
        {
            ClearBeam();
            return;
        }

        RefreshBeam(blockingLayers);
    }

    protected virtual void OnDisable()
    {
        SetBeamVisible(false);
    }

    protected override bool Fire()
    {
        if (Time.timeScale <= 0f)
            return false;

        if (!TryGetBeamBlockingLayers(out LayerMask blockingLayers)
            || GetBeamTransform() == null)
        {
            ClearBeam();
            return false;
        }

        RefreshBeam(blockingLayers);
        var modifiers = WeaponRunModifiers;
        float damageMultiplier = modifiers.LensDamageMultiplier;
        bool applied = beamTarget == null || ApplyBeamEffect(beamTarget, damageMultiplier);
        // Each ray stops at its first obstruction and applies at most one hit.
        if (leftTarget != null && !leftTarget.isDead)
            applied |= ApplyBeamEffect(leftTarget, damageMultiplier);
        if (rightTarget != null && !rightTarget.isDead)
            applied |= ApplyBeamEffect(rightTarget, damageMultiplier);
        return applied;
    }

    protected abstract bool TryGetBeamBlockingLayers(
        out LayerMask blockingLayers);

    protected abstract bool ApplyBeamEffect(Enemy enemy, float damageMultiplier);

    protected virtual Transform GetBeamTransform()
    {
        return projectileSpawn;
    }

    private void RefreshBeam(LayerMask blockingLayers)
    {
        Transform beamTransform = GetBeamTransform();
        if (beamTransform == null)
        {
            ClearBeam();
            return;
        }

        Vector3 origin = beamTransform.position;
        Vector2 direction = beamTransform.up;
        var modifiers = WeaponRunModifiers;
        float range = Mathf.Max(0f, CurrentStats.Range) * modifiers.WeaponRange;
        float width = beamWidth * modifiers.DamageRadius;
        if (range <= 0f || direction.sqrMagnitude <= Mathf.Epsilon)
        {
            ClearBeam();
            return;
        }

        ContactFilter2D filter = new ContactFilter2D
        {
            useLayerMask = true,
            layerMask = blockingLayers,
            useTriggers = true
        };
        var portals = projectileRegistry != null ? projectileRegistry.SpatialPortals : default;
        int visibleSegments = 0;
        beamTarget = TraceBeam(origin, direction, range, width, filter, default, default, portals, ref visibleSegments);
        leftTarget = rightTarget = null;
        if (modifiers.LensReflections > 0)
        {
            EnemyEmissionOriginSettings.TryGetGameplayBounds(Owner?.RunBuffGameplayCamera, origin.z, out var bounds);
            var screen = new EnemyProjectileScreenSettings(true, bounce: true, edges: EnemyChildAttackBoundaries.All,
                overrideBounceTime: true, maximumBounces: modifiers.LensReflections);
            Vector2 left = Quaternion.Euler(0f, 0f, modifiers.LensSideAngle) * direction;
            Vector2 right = Quaternion.Euler(0f, 0f, -modifiers.LensSideAngle) * direction;
            leftTarget = TraceBeam(origin, left, range, width, filter, bounds, screen, portals, ref visibleSegments);
            rightTarget = TraceBeam(origin, right, range, width, filter, bounds, screen, portals, ref visibleSegments);
        }
        for (int i = Mathf.Max(0, visibleSegments - 1); i < extraRenderers.Count; i++)
            extraRenderers[i].enabled = false;
        target = beamTarget;
    }

    private Enemy TraceBeam(Vector3 origin, Vector2 direction, float range, float width,
        ContactFilter2D filter, Rect bounds, EnemyProjectileScreenSettings screen, SpatialPortalPair portals,
        ref int renderIndex)
    {
        EnemyLaserGeometryUtility.BuildPath(origin, direction, range, width, bounds, screen, beamPath, portals: portals);
        Enemy hitEnemy = null;
        foreach (var segment in beamPath)
        {
            Vector3 start = new(segment.Start.x, segment.Start.y, origin.z);
            Vector2 heading = new(segment.Direction.x, segment.Direction.y);
            float length = TraceSegment(start, heading, filter, segment.Length, segment.Width, out hitEnemy);
            UpdateBeamVisual(GetBeamRenderer(renderIndex++), start, start + (Vector3)heading * length, segment.Width);
            if (length < segment.Length) break;
        }
        return hitEnemy;
    }

    private float TraceSegment(Vector3 origin, Vector2 direction, ContactFilter2D filter,
        float range, float width, out Enemy hitEnemy)
    {
        hitEnemy = null;
        if (range <= 0f) return 0f;
        int hitCount = FindBeamHits(origin, direction, filter, range, width);
        float beamLength = range;
        for (int index = 0; index < hitCount; index++)
        {
            RaycastHit2D hit = raycastHits[index];
            Collider2D collider = hit.collider;
            if (collider == null
                || IsOwnerCollider(collider)
                || collider.GetComponentInParent<Buff>() != null
                || IsIgnoredByProjectilePhysics(collider))
                continue;

            if (hit.distance < 0f || hit.distance >= beamLength)
                continue;

            beamLength = hit.distance;
            Enemy enemy = collider.GetComponentInParent<Enemy>();
            hitEnemy = enemy != null && !enemy.isDead ? enemy : null;
        }

        return beamLength;
    }

    private bool IsOwnerCollider(Collider2D collider)
    {
        if (collider.transform.IsChildOf(transform))
            return true;

        return Owner != null && collider.transform.IsChildOf(Owner.transform);
    }

    private bool IsIgnoredByProjectilePhysics(Collider2D collider)
    {
        return projectileCollisionLayerIndex >= 0
            && Physics2D.GetIgnoreLayerCollision(
                projectileCollisionLayerIndex,
                collider.gameObject.layer);
    }

    private static int GetLayerIndex(LayerMask layerMask)
    {
        int mask = layerMask.value;
        for (int layer = 0; layer < 32; layer++)
        {
            if ((mask & (1 << layer)) != 0)
                return layer;
        }

        return -1;
    }

    private int FindBeamHits(
        Vector3 origin,
        Vector2 direction,
        ContactFilter2D filter,
        float range,
        float width)
    {
        // A swept cross-section gives the beam its displayed width without extending its range.
        const float halfDepth = .01f;
        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg - 90f;
        Vector2 size = new(width, 2f * halfDepth);
        Vector2 castOrigin = (Vector2)origin - direction * halfDepth;
        int hitCount = Physics2D.BoxCast(castOrigin, size, angle, direction, filter, raycastHits, range);

        while (hitCount == raycastHits.Length
               && raycastHits.Length < MaximumRaycastBufferSize)
        {
            System.Array.Resize(ref raycastHits, raycastHits.Length * 2);
            hitCount = Physics2D.BoxCast(castOrigin, size, angle, direction, filter, raycastHits, range);
        }

        return hitCount;
    }

    private void EnsureBeamRenderer()
    {
        if (beamRenderer == null)
            beamRenderer = GetComponentInChildren<LineRenderer>(true);

        if (beamRenderer == null)
        {
            GameObject beamObject = new GameObject("Continuous Beam");
            beamObject.transform.SetParent(transform, false);
            beamRenderer = beamObject.AddComponent<LineRenderer>();
        }

        beamRenderer.useWorldSpace = true;
        beamRenderer.positionCount = 2;
        beamRenderer.startWidth = beamWidth;
        beamRenderer.endWidth = beamWidth;
        beamRenderer.numCapVertices = 2;
        beamRenderer.sortingOrder = beamSortingOrder;
        ApplyBeamColor();

        if (beamMaterial != null)
        {
            beamRenderer.sharedMaterial = beamMaterial;
        }
        else if (TryGetComponent(out SpriteRenderer spriteRenderer))
        {
            beamRenderer.sharedMaterial = spriteRenderer.sharedMaterial;
        }

        beamRenderer.enabled = false;
    }

    private void ApplyBeamColor()
    {
        if (beamRenderer == null)
            return;

        Color color = beamColor;
        color.a *= visualAlpha;
        beamRenderer.startColor = beamRenderer.endColor = color;
        foreach (var renderer in extraRenderers)
            renderer.startColor = renderer.endColor = color;
    }

    private LineRenderer GetBeamRenderer(int index)
    {
        if (index == 0) return beamRenderer;
        if (index <= extraRenderers.Count) return extraRenderers[index - 1];
        var segment = new GameObject("Beam Segment").AddComponent<LineRenderer>();
        segment.transform.SetParent(transform, false);
        segment.useWorldSpace = true;
        segment.positionCount = 2;
        segment.numCapVertices = beamRenderer.numCapVertices;
        segment.alignment = beamRenderer.alignment;
        segment.textureMode = beamRenderer.textureMode;
        segment.sortingLayerID = beamRenderer.sortingLayerID;
        segment.sortingOrder = beamRenderer.sortingOrder;
        segment.sharedMaterial = beamRenderer.sharedMaterial;
        segment.startColor = beamRenderer.startColor;
        segment.endColor = beamRenderer.endColor;
        extraRenderers.Add(segment);
        return segment;
    }

    private void UpdateBeamVisual(LineRenderer renderer, Vector3 origin, Vector3 end, float width)
    {
        renderer.startWidth = renderer.endWidth = width;
        renderer.SetPosition(0, origin);
        renderer.SetPosition(1, end);
        renderer.enabled = true;
    }

    private void ClearBeam()
    {
        beamTarget = leftTarget = rightTarget = null;
        target = null;
        SetBeamVisible(false);
    }

    private void SetBeamVisible(bool isVisible)
    {
        if (beamRenderer != null)
            beamRenderer.enabled = isVisible;
        if (!isVisible)
            foreach (var renderer in extraRenderers) renderer.enabled = false;
    }
}

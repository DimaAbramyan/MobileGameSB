using Unity.Mathematics;
using UnityEngine;

internal struct GrazingPass
{
    private int target;
    private bool blocked;
    public bool Awarded;
    internal bool IsBlocked => blocked;
    internal void ClearBlocked() => blocked = false;

    internal bool SameState(in GrazingPass other)
        => target == other.target && blocked == other.blocked && Awarded == other.Awarded;

    public bool Resolve(int targetId, bool eligible, bool hit, bool swept, bool endsInside)
    {
        if (Awarded) return false;
        if (target != targetId)
        {
            target = targetId;
            blocked = false;
        }
        bool award = eligible && !hit && !blocked && swept && !endsInside;
        blocked = endsInside && (blocked || hit || !eligible);
        Awarded = award;
        return award;
    }
}

internal static class GrazingGeometry
{
    internal static EnemyProjectileCollisionTarget Target(Collider2D hitbox)
    {
        var bounds = hitbox.bounds;
        var center = new float2(bounds.center.x, bounds.center.y);
        var target = new EnemyProjectileCollisionTarget
        {
            PreviousCenter = center, Center = center,
            Min = new float2(bounds.min.x, bounds.min.y),
            Max = new float2(bounds.max.x, bounds.max.y)
        };
        SetShape(ref target, hitbox, bounds);
        return target;
    }

    internal static void SetShape(ref EnemyProjectileCollisionTarget target, Collider2D hitbox, Bounds bounds)
    {
        if (hitbox is CircleCollider2D)
        {
            target.IsCircle = 1;
            target.Radius = Mathf.Max(bounds.extents.x, bounds.extents.y);
            return;
        }
        target.BoxRight = new float2(1f, 0f);
        target.BoxHalfSize = new float2(bounds.extents.x, bounds.extents.y);
        if (hitbox is BoxCollider2D box)
        {
            SetOrientedSize(ref target, box.transform, box.size);
            var scale = box.transform.lossyScale;
            target.Radius = box.edgeRadius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y));
        }
        else if (hitbox is CapsuleCollider2D capsule)
        {
            SetOrientedSize(ref target, capsule.transform, capsule.size);
            float halfLength = capsule.direction == CapsuleDirection2D.Horizontal
                ? target.BoxHalfSize.x : target.BoxHalfSize.y;
            target.Radius = math.cmin(target.BoxHalfSize);
            float halfSegment = halfLength - target.Radius;
            target.BoxHalfSize = capsule.direction == CapsuleDirection2D.Horizontal
                ? new float2(halfSegment, 0f) : new float2(0f, halfSegment);
        }
    }

    private static void SetOrientedSize(ref EnemyProjectileCollisionTarget target, Transform owner, Vector2 size)
    {
        Vector2 x = owner.TransformVector(new Vector3(size.x, 0f));
        Vector2 y = owner.TransformVector(new Vector3(0f, size.y));
        target.BoxRight = math.normalizesafe(new float2(x.x, x.y), new float2(1f, 0f));
        target.BoxHalfSize = new float2(x.magnitude, y.magnitude) * .5f;
    }

    internal static void UseOriginalShape(ref EnemyProjectileCollisionTarget target)
    {
        float scale = target.GrazingShapeScale;
        if (scale <= 1f) return;
        target.Radius *= scale;
        target.BoxHalfSize *= scale;
        target.Min = target.Center + (target.Min - target.Center) * scale;
        target.Max = target.Center + (target.Max - target.Center) * scale;
        target.GrazingShapeScale = 1f;
    }

    internal static bool MightReach(EnemyProjectileCollisionTarget target,
        in EnemyProjectilePreviousPosition previous, float2 end, float projectileRadius)
    {
        if (previous.PortalEntry.Exists) return true;
        UseOriginalShape(ref target);
        float2 lower = target.IsCircle != 0 ? target.Center - target.Radius : target.Min;
        float2 upper = target.IsCircle != 0 ? target.Center + target.Radius : target.Max;
        float reach = target.GrazingPadding + projectileRadius;
        return math.all(math.max(previous.Value, end) >= lower - reach)
            && math.all(math.min(previous.Value, end) <= upper + reach);
    }

    internal static bool Resolve(ref GrazingPass pass, EnemyProjectileCollisionTarget target,
        in EnemyProjectilePreviousPosition previous, float2 end, float projectileRadius, bool hit)
    {
        if (pass.Awarded || target.GrazingPadding <= 0f) return false;
        UseOriginalShape(ref target);
        float reach = target.GrazingPadding + projectileRadius;
        if (target.IsCircle == 0)
        {
            target.IsBox = 1;
            reach += target.Radius;
        }
        if (pass.IsBlocked && !previous.PortalEntry.Exists && !Contains(target, previous.Value, reach))
            pass.ClearBlocked();
        bool swept = ProjectileInterceptorSystem.IntersectsPortalSweep(previous, end, target, reach);
        if (!swept && !pass.IsBlocked) return false;
        bool inside = swept && Contains(target, end, reach);
        return pass.Resolve(target.TargetId, target.GrazingEligible != 0, hit, swept, inside);
    }

    private static bool Contains(EnemyProjectileCollisionTarget target, float2 end, float reach)
    {
        float2 offset = end - target.Center;
        if (target.IsCircle != 0) return math.lengthsq(offset) <= math.square(target.Radius + reach);
        float2 right = target.BoxRight;
        float2 local = new float2(math.dot(offset, right), math.dot(offset, new float2(-right.y, right.x)));
        return math.lengthsq(math.max(math.abs(local) - target.BoxHalfSize, 0f)) <= math.square(reach);
    }
}

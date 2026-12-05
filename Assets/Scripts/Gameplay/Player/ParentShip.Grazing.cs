using System.Collections.Generic;
using UnityEngine;

public partial class ParentShip
{
    private Collider2D precisionHitbox;
    private Vector2 originalHitboxSize;
    private float originalHitboxEdgeRadius;
    private float hitboxScale = 1f;
    // Convert the current damage geometry back to its original size for Grazing.
    internal float GrazingShapeScale => 1f / hitboxScale;

    internal void ApplyGrazingHitboxScale(float scale)
    {
        if (hitboxScale == scale) return;
        var hitbox = DamageHitboxCollider;
        if (hitbox != precisionHitbox)
        {
            precisionHitbox = hitbox;
            if (hitbox is CircleCollider2D circle)
                originalHitboxSize = Vector2.one * circle.radius;
            else if (hitbox is BoxCollider2D box)
            {
                originalHitboxSize = box.size;
                originalHitboxEdgeRadius = box.edgeRadius;
            }
            else if (hitbox is CapsuleCollider2D capsule)
                originalHitboxSize = capsule.size;
        }

        switch (hitbox)
        {
            case CircleCollider2D circle:
                circle.radius = originalHitboxSize.x * scale;
                break;
            case BoxCollider2D box:
                box.size = originalHitboxSize * scale;
                box.edgeRadius = originalHitboxEdgeRadius * scale;
                break;
            case CapsuleCollider2D capsule:
                capsule.size = originalHitboxSize * scale;
                break;
            default:
                return;
        }
        hitboxScale = scale;
    }

    internal void CollectWithinOriginalHitbox(List<Collider2D> hits)
    {
        // Direct contact pickup used the same collider as damage. Reuse its
        // original footprint for pickups, alongside the unchanged magnet radius.
        if (precisionHitbox == null || !precisionHitbox.isActiveAndEnabled) return;
        var shape = precisionHitbox.transform;
        var filter = new ContactFilter2D { useTriggers = true };
        filter.SetLayerMask(Physics2D.GetLayerCollisionMask(precisionHitbox.gameObject.layer));
        Vector2 center = shape.TransformPoint(precisionHitbox.offset);
        Vector3 scale = shape.lossyScale;
        Vector2 size = originalHitboxSize * new Vector2(Mathf.Abs(scale.x), Mathf.Abs(scale.y));
        switch (precisionHitbox)
        {
            case CircleCollider2D:
                Physics2D.OverlapCircle(center, Mathf.Max(size.x, size.y), filter, hits);
                break;
            case BoxCollider2D:
                Physics2D.OverlapBox(center, size, shape.eulerAngles.z, filter, hits);
                break;
            case CapsuleCollider2D capsule:
                Physics2D.OverlapCapsule(center, size, capsule.direction, shape.eulerAngles.z, filter, hits);
                break;
        }
        foreach (var collider in hits)
            if (collider != null && !Physics2D.GetIgnoreCollision(precisionHitbox, collider))
                collider.GetComponentInParent<CollectiblePickup>()?.TryCollect(this);
        hits.Clear();
    }
}

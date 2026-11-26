using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Zenject;
public abstract class EnemyProjectile: MonoBehaviour
{
    [Inject] private GameSettings gameSettings;
    private EnemyProjectileCollisionRegistry projectileCollisionRegistry;
    private GrazingPass grazingPass;
    private Collider2D grazingCollider;
    private bool grazingColliderCached;

    protected void CheckGrazing(Vector2 displacement)
    {
        if (projectileCollisionRegistry == null || grazingPass.Awarded || gameSettings?.IsGodModeOn == true) return;
        if (!grazingColliderCached)
        {
            grazingColliderCached = true;
            grazingCollider = GetComponentInChildren<Collider2D>();
        }
        projectileCollisionRegistry.CheckLegacyGrazing(ref grazingPass, grazingCollider, displacement);
    }

    [Inject]
    private void BindProjectileRegistry([InjectOptional] EnemyProjectileCollisionRegistry registry)
    {
        if (projectileCollisionRegistry != null) projectileCollisionRegistry.UnregisterLegacyProjectile(this);
        projectileCollisionRegistry = registry;
        if (!isActiveAndEnabled) return;
        if (registry != null) registry.RegisterLegacyProjectile(this);
        RefreshCharacteristicVisual();
    }

    private bool ProtectedByAnomaly => projectileCollisionRegistry != null
        && projectileCollisionRegistry.AnomalyProtectsProjectiles;
    private EnemyProjectileCharacteristic DestructionCharacteristic => ProtectedByAnomaly
        ? EnemyProjectileCharacteristic.Indestructible : Characteristic;
    protected float EffectiveSpeedMultiplier => SpeedMultiplier
        * (projectileCollisionRegistry != null
            ? projectileCollisionRegistry.EvaluateActiveSpeedMultiplier(transform.position) : 1f);
    private bool canUsePortals;
    protected bool TryMoveThroughPortal(Vector3 from, Vector3 to, out Vector3 destination)
    {
        destination = to;
        return canUsePortals && projectileCollisionRegistry != null
            && SpatialPortalGeometry.TryMoveTransform(projectileCollisionRegistry.SpatialPortals, from, to, out destination);
    }

    protected float _start_pos;
    protected Vector3 _current_pos;
    protected float SpeedMultiplier = 1;
    [SerializeField] protected float Speed;
    [SerializeField] protected float _damage;
    private SpriteRenderer tintedRenderer;
    private Color originalColour;
    public EnemyProjectileCharacteristic Characteristic =>
        TryGetComponent(out EnemyProjectileAuthoring authoring)
            ? authoring.Characteristic : EnemyProjectileCharacteristic.Fragile;

    protected virtual void OnEnable()
    {
        grazingPass = default;
        canUsePortals = TryGetComponent(out EnemyProjectileAuthoring setup)
            ? !setup.ExcludesPortals : !SpatialPortalGeometry.HasTrail(this);
        if (projectileCollisionRegistry != null) projectileCollisionRegistry.RegisterLegacyProjectile(this);
        RefreshCharacteristicVisual();
    }

    internal void RefreshCharacteristicVisual()
    {
        RestoreCharacteristicVisual();
        bool hasAuthoring = TryGetComponent(out EnemyProjectileAuthoring authoring);
        var characteristic = hasAuthoring ? authoring.Characteristic : EnemyProjectileCharacteristic.Fragile;
        bool showProtection = ProtectedByAnomaly && characteristic != EnemyProjectileCharacteristic.Indestructible;
        if (!showProtection && characteristic != EnemyProjectileCharacteristic.Fragile) return;
        tintedRenderer = hasAuthoring ? authoring.VisualRenderer
            : showProtection ? GetComponentInChildren<SpriteRenderer>() : null;
        if (tintedRenderer == null) return;
        originalColour = tintedRenderer.color;
        var tint = showProtection ? EnemyProjectileCharacteristics.AnomalyProtectedColour
            : EnemyProjectileCharacteristics.FragileColour;
        tint.a = originalColour.a;
        tintedRenderer.color = tint;
    }

    protected virtual void OnDisable()
    {
        if (projectileCollisionRegistry != null) projectileCollisionRegistry.UnregisterLegacyProjectile(this);
        RestoreCharacteristicVisual();
    }

    private void RestoreCharacteristicVisual()
    {
        if (tintedRenderer == null) return;
        tintedRenderer.color = originalColour;
        tintedRenderer = null;
    }

    public bool TryDestroyByAbility(IEnemyProjectileDestructionAbility ability)
    {
        if (!ability.CanDestroyProjectile(DestructionCharacteristic)) return false;
        return TryDestroyByAbility(
            ability.ProjectileDestructionPolicy == EnemyProjectileDestructionPolicy.NormalAndFragile);
    }

    public bool TryDestroyByAbility(bool destroysNormal = false)
    {
        if (!gameObject.activeInHierarchy
            || !EnemyProjectileCharacteristics.CanBeDestroyed(DestructionCharacteristic, destroysNormal))
            return false;
        gameObject.SetActive(false);
        Destroy(gameObject);
        return true;
    }

    public void DestroyForSystemCleanup()
    {
        gameObject.SetActive(false);
        Destroy(gameObject);
    }

    public virtual void TransformPosition(){}
    public virtual void DestroyProjByRange() { }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        EnemyProjectileInterceptor interceptor =
            collision.collider.GetComponentInParent<EnemyProjectileInterceptor>();
        if (interceptor != null)
        {
            interceptor.TryDestroyEnemyProjectile(this);
            return;
        }

        ParentShip receiver =
            collision.collider.GetComponentInParent<ParentShip>();

        if (receiver != null && !gameSettings.IsGodModeOn)
        {
            receiver.TryTakeDamage(_damage);
        }

        if (receiver == null && ProtectedByAnomaly
            && EnemyProjectileCharacteristics.IsPlayerAttackCollider(collision.collider)) return;
        if (Characteristic != EnemyProjectileCharacteristic.Indestructible) Destroy(gameObject);
    }
    public void SetMultiplier(float multiplier)
    { this.SpeedMultiplier = multiplier; }

    public void SetDamageMultiplier(float multiplier)
    {
        _damage *= Mathf.Max(0.01f, multiplier);
    }
}

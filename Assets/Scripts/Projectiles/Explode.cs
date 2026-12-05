using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Zenject;
using FMODUnity;

public class Explode : MonoBehaviour
{
    [Inject] SoundManager soundManager;
    [SerializeField] EventReference explosionSound;
    [SerializeField] private float damage;
    [SerializeField] private Collider2D explosionCollider;
    [SerializeField] private float activeTime = 0.1f;
    [SerializeField] private bool destroyAfterExplosion = true;
    [SerializeField] private float destroyDelay = 0.5f;

    private HashSet<GameObject> damagedObjects = new HashSet<GameObject>();
    private EnemyDamageType damageType = EnemyDamageType.Kinetick;
    private bool bypassesEnemyShield;
    private ParentShip owner;
    private DealDamageManager dealDamageManager;
    private bool isProjectileExplosion;
    private bool isWeaponExplosion;

    internal void MarkProjectileExplosion(bool fromWeapon)
    {
        isProjectileExplosion = true;
        isWeaponExplosion = fromWeapon;
    }

    /// <summary>
    /// Read by the Entity explosion spawner. The prefab remains the designer
    /// configuration and visual source; it is not instantiated for ECS shots.
    /// </summary>
    public float ActiveTime => Mathf.Max(0.001f, activeTime);

    private void Awake()
    {
        soundManager?.PlaySound(explosionSound, transform.position);
        if (explosionCollider == null)
        {
            explosionCollider = GetComponent<Collider2D>();
        }

        explosionCollider.isTrigger = true;

        StartCoroutine(ExplosionRoutine());
    }

    private IEnumerator ExplosionRoutine()
    {
        yield return new WaitForSeconds(activeTime);

        explosionCollider.enabled = false;

        damagedObjects.Clear();

        if (destroyAfterExplosion)
        {
            yield return new WaitForSeconds(destroyDelay);
            Destroy(gameObject);
        }
    }

    protected virtual void OnTriggerEnter2D(Collider2D collision)
    {
        if (damagedObjects.Contains(collision.gameObject))
            return;

        iDamagable receiver = collision.gameObject.GetComponent<iDamagable>();
        if (receiver != null)
        {
            Debug.Log($"Взрыв наносит урон: {collision.gameObject.name}, урон: {damage}");
            DealDamage(receiver);
            damagedObjects.Add(collision.gameObject);
        }
    }

    protected virtual void OnTriggerStay2D(Collider2D collision)
    {
        if (damagedObjects.Contains(collision.gameObject))
            return;

        iDamagable receiver = collision.gameObject.GetComponent<iDamagable>();
        if (receiver != null)
        {
            Debug.Log($"Взрыв наносит урон (Stay): {collision.gameObject.name}");
            DealDamage(receiver);
            damagedObjects.Add(collision.gameObject);
        }
    }

    public void SetDamage(float newDamage)
    {
        damage = newDamage;
    }

    public void SetDamage(
        float newDamage,
        EnemyDamageType newDamageType)
    {
        damage = newDamage;
        damageType = newDamageType;
    }

    public void SetDamage(
        float newDamage,
        EnemyDamageType newDamageType,
        bool bypassesEnemyShield,
        ParentShip damageOwner,
        DealDamageManager manager)
    {
        SetDamage(newDamage, newDamageType);
        this.bypassesEnemyShield = bypassesEnemyShield;
        owner = damageOwner;
        dealDamageManager = manager;
    }

    public void SetRadius(float radius)
    {
        if (radius <= 0f || explosionCollider == null)
            return;

        if (explosionCollider is CircleCollider2D circle)
        {
            circle.radius = radius;
            return;
        }

        if (explosionCollider is BoxCollider2D box)
            box.size = Vector2.one * radius * 2f;
    }

    private void DealDamage(iDamagable target)
    {
        float amount = damage;
        if (isProjectileExplosion && owner != null)
            amount *= owner.AnomalyProjectileDamageMultiplier * (isWeaponExplosion ? owner.RunWeaponDamageMultiplier : 1f);
        if (dealDamageManager != null)
        {
            dealDamageManager.DealDamage(
                target,
                owner,
                amount,
                damageType,
                bypassesEnemyShield);
            return;
        }

        if (owner != null) amount *= owner.RunBarrierDamageMultiplier;
        if (target is Enemy enemy)
            enemy.TakeDamageWithType(amount, damageType);
        else
            target.TakeDamage(amount);
    }

    private void OnDrawGizmosSelected()
    {
        if (explosionCollider != null)
        {
            Gizmos.color = Color.red;

            if (explosionCollider is CircleCollider2D circle)
            {
                Gizmos.DrawWireSphere(transform.position, circle.radius);
            }
            else if (explosionCollider is BoxCollider2D box)
            {
                Gizmos.DrawWireCube(transform.position + (Vector3)box.offset, box.size);
            }
        }
    }
}

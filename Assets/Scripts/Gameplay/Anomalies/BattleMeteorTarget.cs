using UnityEngine;

public sealed class BattleMeteorTarget : MonoBehaviour, iDamagable, IEntityProjectileDamageReceiver, IProjectileDamageReceiver
{
    private BattleAnomalyRuntime runtime;
    internal int Id;
    internal bool IsLive;
    internal SpriteRenderer Renderer, Outline;
    internal CircleCollider2D Hitbox;

    internal void Initialize(BattleAnomalyRuntime owner, SpriteRenderer renderer, CircleCollider2D collider)
    {
        runtime = owner;
        Renderer = renderer;
        Hitbox = collider;
    }

    private bool CanReceive => Id != 0 && IsLive && Hitbox.enabled;
    public bool CanReceiveEntityProjectileDamage(ParentShip owner, EnemyDamageType damageType) => CanReceive && owner != null;
    public void ReceiveEntityProjectileDamage(ParentShip owner, EnemyDamageType damageType, float damage)
    {
        if (CanReceiveEntityProjectileDamage(owner, damageType)) runtime.Damage(this, damage);
    }
    public bool CanReceiveProjectileDamage(Projectile projectile) => CanReceive && projectile != null && projectile.Owner != null;
    public void ReceiveProjectileDamage(Projectile projectile, float damage)
    {
        if (CanReceiveProjectileDamage(projectile)) TakeDamage(damage);
    }

    public void TakeDamage(float damage)
    {
        if (CanReceive) runtime.Damage(this, damage);
    }

    public void Dying() => TakeDamage(float.MaxValue);
}

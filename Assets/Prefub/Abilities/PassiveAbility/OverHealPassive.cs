using System;
using UnityEngine;

public enum ShipBarrierType { Temporary, Permanent }

[DisallowMultipleComponent]
public class ExtraHealthPassive : PassiveAbility
{
    public event Action<float> OnExtraHealthChanged;
    public event Action<float> OnBarrierHealthChanged;
    public event Action<float> OnMaximumExtraHealthChanged;

    private float temporary;
    private float permanent;
    public float ExtraHealth => temporary;
    public float BarrierHealth => (float)Math.Min((double)temporary + permanent, float.MaxValue);
    public float BarrierDisplayMaximum => Mathf.Max(MaximumExtraHealth, BarrierHealth);

    // Existing tuning applies only to the overheal conversion.
    [SerializeField]
    public float MaximumExtraHealth = 1f;

    private bool subscribed;

    private void Awake() => Init(GetComponent<ParentShip>());
    private void OnEnable() => Init(GetComponent<ParentShip>());
    private void OnDisable() => Unbind();
    private void OnDestroy() => Unbind();

    private void OnValidate()
    {
        MaximumExtraHealth = Mathf.Max(0f, MaximumExtraHealth);
        OnMaximumExtraHealthChanged?.Invoke(BarrierDisplayMaximum);
    }

    public override void Init(ParentShip ship)
    {
        if (subscribed && owner == ship)
            return;
        Unbind();
        owner = ship;
        if (owner == null || !isActiveAndEnabled)
            return;

        owner.OnHealOverflow += HandleOverflow;
        subscribed = true;
    }

    private void Unbind()
    {
        if (subscribed && owner != null)
            owner.OnHealOverflow -= HandleOverflow;
        subscribed = false;
    }

    public void SubscribeExtraHealth(Action<float> handler) => OnExtraHealthChanged += handler;
    public void UnsubscribeExtraHealth(Action<float> handler) => OnExtraHealthChanged -= handler;
    public void SubscribeBarrierHealth(Action<float> handler) => OnBarrierHealthChanged += handler;
    public void UnsubscribeBarrierHealth(Action<float> handler) => OnBarrierHealthChanged -= handler;

    internal float GetBarrier(ShipBarrierType type) => type switch
    {
        ShipBarrierType.Temporary => temporary,
        ShipBarrierType.Permanent => permanent,
        _ => throw new ArgumentOutOfRangeException(nameof(type))
    };

    internal float AddBarrier(ShipBarrierType type, float amount)
    {
        if (owner == null || owner.IsDestroyed || !float.IsFinite(amount) || amount <= 0f) return 0f;
        if (type == ShipBarrierType.Temporary)
        {
            float converted = owner.ReserveCrystallization(amount, permanent);
            if (converted > 0f)
            {
                float nextTemporary = (float)Math.Min((double)temporary + (amount - converted), float.MaxValue);
                float nextPermanent = (float)Math.Min((double)permanent + converted, float.MaxValue);
                float granted = (nextTemporary - temporary) + (nextPermanent - permanent);
                RestoreBarriers(nextTemporary, nextPermanent);
                return granted;
            }
        }
        float before = GetBarrier(type);
        float after = (float)Math.Min((double)before + amount, float.MaxValue);
        SetBarrier(type, after);
        return after - before;
    }

    internal float RemoveBarrier(ShipBarrierType type, float amount)
    {
        if (!float.IsFinite(amount) || amount <= 0f) return 0f;
        float before = GetBarrier(type);
        float removed = Mathf.Min(before, amount);
        SetBarrier(type, before - removed);
        return removed;
    }

    internal void RestoreBarriers(float temporaryValue, float permanentValue)
    {
        float previousTemporary = temporary;
        float previousTotal = BarrierHealth;
        float previousMaximum = BarrierDisplayMaximum;
        temporary = temporaryValue;
        permanent = permanentValue;
        if (previousMaximum != BarrierDisplayMaximum)
            OnMaximumExtraHealthChanged?.Invoke(BarrierDisplayMaximum);
        if (previousTemporary != temporary)
            OnExtraHealthChanged?.Invoke(temporary);
        if (previousTotal != BarrierHealth)
            OnBarrierHealthChanged?.Invoke(BarrierHealth);
    }

    private void SetBarrier(ShipBarrierType type, float amount)
    {
        if (type == ShipBarrierType.Temporary) RestoreBarriers(amount, permanent);
        else RestoreBarriers(temporary, amount);
    }

    // Compatibility for existing effects that issue or spend former extra health.
    public float AddExtraHealth(float amount) => AddBarrier(ShipBarrierType.Temporary, amount);
    public void SetExtraHealth(float amount)
    {
        if (float.IsFinite(amount)) SetBarrier(ShipBarrierType.Temporary, Mathf.Max(0f, amount));
    }

    private float HandleOverflow(float overflow)
    {
        float space = Mathf.Max(0f, MaximumExtraHealth - temporary);
        return overflow - AddBarrier(ShipBarrierType.Temporary, Mathf.Min(space, overflow));
    }
}

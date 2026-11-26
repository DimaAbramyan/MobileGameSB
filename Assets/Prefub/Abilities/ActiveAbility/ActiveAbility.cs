using UnityEngine;
using Zenject;

public enum UltimateAbilityMode
{
    Active,
    Toggle,
    Charges
}

public abstract partial class ActiveAbility : MonoBehaviour
{
    public virtual IStatValueProvider DisplayStatSnapshot => null;
    [Inject] protected AudioDatabase audioDatabase;
    [Inject] protected SoundManager audioManager;
    [InjectOptional] private PlayerController actionOwner;
    [InjectOptional] private Game.Infrastructure.Analytics.GameplayAnalytics analytics;
    public event System.Action<ParentShip> Activated;

    [SerializeField]
    private UltimateAbilityMode abilityMode = UltimateAbilityMode.Active;

    [SerializeField] protected float cooldown;
    protected float cooldownTimer;

    [Header("Toggle")]
    [SerializeField, Min(0.01f)]
    private float toggleMaximumTime = 3f;

    [SerializeField, Min(0.01f)]
    private float toggleTimeCostPerSecond = 1f;

    [SerializeField, Min(0f)]
    private float toggleRechargeStartTime;

    [SerializeField, Min(0.01f)]
    private float toggleRechargeDuration = 3f;

    [SerializeField]
    private float toggleTimeRemaining = 3f;

    [Header("Charges")]
    [SerializeField, Min(1)]
    private int maxCharges = 1;

    [SerializeField]
    private int currentCharges = 1;
    private int appliedRunCharges;
    private bool appliedOverclock;
    private float activationIntervalRemaining;

    [SerializeField]
    protected ParentShip owner;

    private ParentShip activeToggleOwner;
    private bool toggleIsActive;
    private float toggleRechargeElapsed;

    public event System.Action<ActiveAbility> OnAbilityDeactivated;

    public UltimateAbilityMode AuthoredAbilityMode => abilityMode;
    public UltimateAbilityMode AbilityMode => IsOverclocked ? UltimateAbilityMode.Charges : abilityMode;
    public bool IsOverclocked => owner != null && owner.RunOverclockCharges > 0;
    public float ActivationIntervalRemaining => IsOverclocked ? activationIntervalRemaining : 0f;
    public bool ChargeActivationBlockedByEffect => toggleIsActive || HasBlockingActiveEffect;
    public float NextChargeUseRemaining => CurrentCharges == 0
        ? Mathf.Max(ActivationIntervalRemaining, CooldownRemaining) : ActivationIntervalRemaining;
    protected bool HasRestoredRecoveryState { get; private set; }
    protected virtual bool HasBlockingActiveEffect => false;
    public virtual bool DealsActiveAbilityDamage => false;
    private float RunCooldownMultiplier => owner != null ? owner.RunAbilityCooldownMultiplier : 1f;
    public float CooldownDuration => Mathf.Max(0f, cooldown) * RunCooldownMultiplier;
    public float CooldownRemaining => Mathf.Max(0f, cooldownTimer);
    public bool IsCoolingDown => cooldownTimer > 0f;

    internal bool IsRecovering
    {
        get
        {
            SynchronizeRunCharges();
            return AbilityMode switch
            {
                UltimateAbilityMode.Charges => !toggleIsActive && currentCharges < MaxCharges && IsCoolingDown,
                UltimateAbilityMode.Toggle => !toggleIsActive && (IsCoolingDown || toggleTimeRemaining < ToggleMaximumTime),
                _ => IsCoolingDown
            };
        }
    }

    internal void ReduceRemainingRecoveryFraction(float fraction)
    {
        if (fraction <= 0f || !IsRecovering) return;

        if (AbilityMode != UltimateAbilityMode.Toggle)
        {
            ReduceCooldown(CooldownRemaining * fraction);
            return;
        }

        // A held ability recovers a time reserve after a delay. Reduce the
        // remaining delay-plus-refill, alongside its separate cooldown gate.
        cooldownTimer *= 1f - fraction;
        float delay = Mathf.Max(0f, toggleRechargeStartTime * RunCooldownMultiplier - toggleRechargeElapsed);
        float rechargeDuration = toggleRechargeDuration * RunCooldownMultiplier;
        float missingReserve = Mathf.Max(0f, ToggleMaximumTime - toggleTimeRemaining);
        if (missingReserve <= 0f) return;
        float timeSaved = (delay + rechargeDuration * (missingReserve / ToggleMaximumTime)) * fraction;
        toggleRechargeElapsed += Mathf.Min(timeSaved, delay);
        float refillTime = Mathf.Max(0f, timeSaved - delay);
        toggleTimeRemaining = Mathf.Min(ToggleMaximumTime,
            toggleTimeRemaining + refillTime * (ToggleMaximumTime / rechargeDuration));
    }
    public float CooldownProgress01 =>
        CooldownDuration <= 0f
            ? 1f
            : Mathf.Clamp01(1f - CooldownRemaining / CooldownDuration);
    public float CooldownRemaining01 =>
        CooldownDuration <= 0f
            ? 0f
            : Mathf.Clamp01(CooldownRemaining / CooldownDuration);
    public float ToggleTimeRemaining => Mathf.Max(0f, toggleTimeRemaining);
    public float ToggleMaximumTime => Mathf.Max(0.01f, toggleMaximumTime);
    public float ToggleTimeRemaining01 =>
        Mathf.Clamp01(ToggleTimeRemaining / ToggleMaximumTime);
    public bool IsToggleActive => toggleIsActive;
    public int CurrentCharges { get { SynchronizeRunCharges(); return Mathf.Clamp(currentCharges, 0, MaxCharges); } }
    public int MaxCharges => BaseChargeCapacity + RunChargeBonus;
    private int BaseChargeCapacity => IsOverclocked && abilityMode != UltimateAbilityMode.Charges
        ? owner.RunOverclockCharges : Mathf.Max(1, maxCharges);
    private int RunChargeBonus => AbilityMode == UltimateAbilityMode.Charges && owner != null
        ? Mathf.Min(owner.RunAbilityCharges, int.MaxValue - BaseChargeCapacity) : 0;
    private void SynchronizeRunCharges()
    {
        int bonus = RunChargeBonus;
        bool overclock = IsOverclocked;
        if (overclock != appliedOverclock)
        {
            appliedOverclock = overclock;
            activationIntervalRemaining = 0f;
            if (abilityMode != UltimateAbilityMode.Charges)
            {
                currentCharges = overclock ? MaxCharges : Mathf.Max(1, maxCharges);
                cooldownTimer = 0f;
                appliedRunCharges = bonus;
                return;
            }
        }
        if (bonus == appliedRunCharges) return;
        currentCharges = (int)System.Math.Clamp((long)currentCharges + bonus - appliedRunCharges, 0L, MaxCharges);
        appliedRunCharges = bonus;
    }
    public float ChargeRechargeProgress01 =>
        CooldownDuration <= 0f || CurrentCharges >= MaxCharges
            ? 1f
            : Mathf.Clamp01(1f - CooldownRemaining / CooldownDuration);
    public float ChargeFill01
    {
        get
        {
            if (MaxCharges <= 0)
                return 0f;

            float restoredCharges = CurrentCharges;
            if (CurrentCharges < MaxCharges)
                restoredCharges += ChargeRechargeProgress01;

            return Mathf.Clamp01(restoredCharges / MaxCharges);
        }
    }

    /// <summary>
    /// Amount of the ability's recovery resource that is currently missing.
    /// A regular cooldown contributes 1, while charge and toggle abilities
    /// contribute the missing fraction of their charge resource.
    /// </summary>
    public float RecoveryNeed
    {
        get
        {
            switch (AbilityMode)
            {
                case UltimateAbilityMode.Charges:
                    return Mathf.Clamp01(
                        (float)(MaxCharges - CurrentCharges) / MaxCharges);

                case UltimateAbilityMode.Toggle:
                    return Mathf.Max(
                        IsCoolingDown ? 1f : 0f,
                        1f - ToggleTimeRemaining01);

                default:
                    return IsCoolingDown ? 1f : 0f;
            }
        }
    }

    public AbilityMetaRecoverySettings ExportMetaRecoverySettings()
    {
        return new AbilityMetaRecoverySettings
        {
            Mode = abilityMode,
            Cooldown = cooldown,
            MaxCharges = maxCharges,
            ToggleMaximumTime = toggleMaximumTime,
            ToggleTimeCostPerSecond = toggleTimeCostPerSecond,
            ToggleRechargeStartTime = toggleRechargeStartTime,
            ToggleRechargeDuration = toggleRechargeDuration
        };
    }

    public void ApplyShipMetaStats(ShipMetaRuntimeStats stats)
    {
        if (stats.TryGetContract(
                out AbilityRecoveryShipMetaContract recovery)
            && recovery.AbilityMode == abilityMode)
        {
            ApplyMetaRecoverySettings(recovery.Settings);
        }

        ApplySpecificShipMetaStats(stats);
        ValidateRuntimeValues();
    }

    public virtual void ApplyBattleAbilityDamageMultiplier(
        float damageMultiplier)
    {
    }

    protected virtual void ApplySpecificShipMetaStats(
        ShipMetaRuntimeStats stats)
    {
    }

    protected void NotifyAbilityDeactivated()
    {
        OnAbilityDeactivated?.Invoke(this);
    }

    private void ApplyMetaRecoverySettings(
        AbilityMetaRecoverySettings settings)
    {
        cooldown = Mathf.Max(0f, settings.Cooldown);

        if (abilityMode == UltimateAbilityMode.Charges)
        {
            maxCharges = Mathf.Max(1, settings.MaxCharges);
            SynchronizeRunCharges();
            currentCharges = Mathf.Clamp(currentCharges, 0, MaxCharges);
            return;
        }

        if (abilityMode != UltimateAbilityMode.Toggle)
            return;

        toggleMaximumTime = Mathf.Max(0.01f, settings.ToggleMaximumTime);
        toggleTimeCostPerSecond = Mathf.Max(
            0.01f,
            settings.ToggleTimeCostPerSecond);
        toggleRechargeStartTime = Mathf.Clamp(
            settings.ToggleRechargeStartTime,
            0f,
            toggleMaximumTime);
        toggleRechargeDuration = Mathf.Max(0.01f, settings.ToggleRechargeDuration);
        toggleTimeRemaining = Mathf.Clamp(
            toggleTimeRemaining,
            0f,
            toggleMaximumTime);
    }

    protected virtual void Awake()
    {
        owner = GetComponent<ParentShip>();
        ValidateRuntimeValues();
    }

    public abstract bool Activate(ParentShip owner);

    protected virtual bool StartsCooldownOnActivation => true;

    public void TryActivate(ParentShip owner)
    {
        if (actionOwner != null && actionOwner.ActionLocks.Blocks(PlayerActions.Ability)) return;
        ValidateRuntimeValues();

        switch (AbilityMode)
        {
            case UltimateAbilityMode.Toggle:
                TryActivateToggle(owner);
                break;
            case UltimateAbilityMode.Charges:
                TryActivateCharge(owner);
                break;
            default:
                TryActivateActive(owner);
                break;
        }
    }

    public virtual void Release(ParentShip owner) { }

    public void TryRelease(ParentShip owner)
    {
        if (abilityMode != UltimateAbilityMode.Toggle || !toggleIsActive)
        {
            Release(owner);
            return;
        }

        StopToggle(owner, true);
    }

    /// <summary>
    /// Instantly restores this ability's reusable resource. Charge abilities
    /// receive every charge, and toggle abilities receive their full reserve.
    /// </summary>
    public bool RestoreAllRecoveryResources()
    {
        if (RecoveryNeed <= 0f)
            return false;

        cooldownTimer = 0f;

        switch (AbilityMode)
        {
            case UltimateAbilityMode.Charges:
                currentCharges = MaxCharges;
                break;

            case UltimateAbilityMode.Toggle:
                toggleTimeRemaining = ToggleMaximumTime;
                toggleRechargeElapsed = 0f;
                break;
        }

        return true;
    }

    /// <summary>Advances current recovery in seconds, including the Toggle reserve and its recharge delay.</summary>
    public bool ReduceCooldown(float seconds)
    {
        if (!(seconds > 0f))
            return false;

        SynchronizeRunCharges();
        if (IsOverclocked && toggleIsActive) return false;
        bool hadCooldown = cooldownTimer > 0f;
        cooldownTimer = Mathf.Max(0f, cooldownTimer - seconds);
        if (AbilityMode == UltimateAbilityMode.Toggle && toggleTimeRemaining < toggleMaximumTime)
        {
            UpdateToggleRecharge(seconds);
            return true;
        }
        if (AbilityMode == UltimateAbilityMode.Charges && hadCooldown && cooldownTimer <= 0f)
        {
            if (currentCharges < MaxCharges) currentCharges++;
            if (currentCharges < MaxCharges)
                StartCooldown();
        }
        return hadCooldown;
    }

    public void RestartRecovery()
    {
        TryRelease(owner);
        SynchronizeRunCharges();
        activationIntervalRemaining = 0f;
        if (AbilityMode == UltimateAbilityMode.Charges)
            currentCharges = 0;
        if (abilityMode == UltimateAbilityMode.Toggle)
        {
            toggleTimeRemaining = 0f;
            toggleRechargeElapsed = 0f;
        }
        cooldownTimer = 0f;
        StartCooldown();
    }

    protected void StartCooldown()
    {
        if (IsOverclocked && (toggleIsActive || currentCharges >= MaxCharges || cooldownTimer > 0f)) return;
        cooldownTimer = CooldownDuration;

        if (abilityMode != UltimateAbilityMode.Toggle || toggleIsActive)
            return;

        toggleRechargeElapsed = 0f;
    }

    protected virtual void Update()
        => UpdateRecovery(Time.deltaTime);

    private void UpdateRecovery(float deltaTime)
    {
        SynchronizeRunCharges();
        activationIntervalRemaining = Mathf.Max(0f, activationIntervalRemaining - deltaTime);

        if (AbilityMode == UltimateAbilityMode.Charges)
        {
            if (toggleIsActive) UpdateActiveToggle(deltaTime);
            else UpdateCharges(deltaTime);
            return;
        }

        if (cooldownTimer > 0f)
        {
            cooldownTimer = Mathf.Max(0f, cooldownTimer - deltaTime);

        }

        if (abilityMode == UltimateAbilityMode.Toggle && !toggleIsActive)
            UpdateToggleRecharge(deltaTime);

        if (toggleIsActive) UpdateActiveToggle(deltaTime);
    }

    private void UpdateActiveToggle(float deltaTime)
    {
        toggleTimeRemaining = Mathf.Max(
            0f,
            toggleTimeRemaining - toggleTimeCostPerSecond * deltaTime);

        if (toggleTimeRemaining <= 0f)
            StopToggle(activeToggleOwner, true);
    }

    private void UpdateToggleRecharge(float deltaTime)
    {
        if (toggleTimeRemaining >= toggleMaximumTime)
            return;

        toggleRechargeElapsed += deltaTime;
        if (toggleRechargeElapsed < toggleRechargeStartTime * RunCooldownMultiplier)
            return;

        float rechargePerSecond = toggleMaximumTime / (toggleRechargeDuration * RunCooldownMultiplier);
        toggleTimeRemaining = Mathf.Min(
            toggleMaximumTime,
            toggleTimeRemaining + rechargePerSecond * deltaTime);
    }

    protected virtual void OnDisable()
    {
        if (toggleIsActive)
            StopToggle(activeToggleOwner, false);
    }

    protected bool TryActivateActive(ParentShip owner)
    {
        if (cooldownTimer > 0f || !Activate(owner))
            return false;

        if (StartsCooldownOnActivation) StartCooldown();
        PublishSuccessfulActivation(owner, UltimateAbilityMode.Active);
        return true;
    }

    private void TryActivateToggle(ParentShip owner)
    {
        if (toggleIsActive || cooldownTimer > 0f)
            return;

        if (toggleTimeRemaining <= 0f)
            return;

        if (!Activate(owner))
            return;

        activeToggleOwner = owner;
        toggleIsActive = true;
        PublishSuccessfulActivation(owner, UltimateAbilityMode.Toggle);
    }

    protected bool TryActivateCharge(ParentShip owner)
    {
        SynchronizeRunCharges();
        if (owner == null || owner.IsDestroyed || currentCharges <= 0
            || ActivationIntervalRemaining > 0f || ChargeActivationBlockedByEffect || !Activate(owner))
            return false;

        currentCharges = Mathf.Max(0, currentCharges - 1);
        if (IsOverclocked)
        {
            activationIntervalRemaining = owner.RunOverclockInterval;
            if (abilityMode == UltimateAbilityMode.Toggle)
            {
                toggleTimeRemaining = toggleMaximumTime;
                activeToggleOwner = owner;
                toggleIsActive = true;
            }
        }

        if (currentCharges < MaxCharges && cooldownTimer <= 0f)
            StartCooldown();
        PublishSuccessfulActivation(owner, UltimateAbilityMode.Charges);
        return true;
    }

    private void PublishSuccessfulActivation(ParentShip ship, UltimateAbilityMode usedMode)
    {
        ship?.NotifyRunBuffAbilityActivated(usedMode);
        analytics?.AbilityUsed(ship != null ? ship.RunSlot : -1);
        Activated?.Invoke(ship);
    }

    private void StopToggle(ParentShip releaseOwner, bool startCooldown)
    {
        toggleIsActive = false;
        activeToggleOwner = null;
        Release(releaseOwner);
        NotifyAbilityDeactivated();

        if (startCooldown)
            StartCooldown();
    }

    private void UpdateCharges(float deltaTime)
    {
        SynchronizeRunCharges();
        if (currentCharges >= MaxCharges)
        {
            cooldownTimer = 0f;
            return;
        }

        if (cooldownTimer <= 0f)
            StartCooldown();

        cooldownTimer = Mathf.Max(0f, cooldownTimer - deltaTime);
        if (cooldownTimer > 0f)
            return;

        currentCharges++;

        if (currentCharges < MaxCharges)
            StartCooldown();
    }

    private void ValidateRuntimeValues()
    {
        cooldown = Mathf.Max(0f, cooldown);
        toggleMaximumTime = Mathf.Max(0.01f, toggleMaximumTime);
        toggleRechargeDuration = Mathf.Max(0.01f, toggleRechargeDuration);
        toggleTimeCostPerSecond = Mathf.Max(0.01f, toggleTimeCostPerSecond);
        toggleRechargeStartTime = Mathf.Clamp(
            toggleRechargeStartTime,
            0f,
            toggleMaximumTime);
        toggleTimeRemaining = Mathf.Clamp(
            toggleTimeRemaining,
            0f,
            toggleMaximumTime);
        maxCharges = Mathf.Max(1, maxCharges);
        SynchronizeRunCharges();
        currentCharges = Mathf.Clamp(currentCharges, 0, MaxCharges);
    }

#if UNITY_EDITOR
    protected virtual void OnValidate()
    {
        ValidateRuntimeValues();
    }
#endif
}

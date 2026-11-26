using UnityEngine;
using UnityEngine.Serialization;

// Kept only to migrate serialized attack settings from the earlier combined mode.
public enum DirectedWaveAttackType
{
    ShootFromFormation,
    DiveAndShoot,
    ShootForward
}

public enum DirectedWaveAttackFireMode
{
    Aimed,
    Stationary = 1,
    None,
    [InspectorName("Forward When Player Ahead")]
    ForwardWhenPlayerAhead,
    [InspectorName("Default")]
    Default = 4
}

public enum DirectedWaveAttackMovementMode
{
    None,
    MoveToPlayer,
    FlyThroughDive
}

public enum DirectedWaveDiveSchedulingMode
{
    WaitForReturn,
    StartNextWhileReturning
}

public enum DirectedWaveAttackAimMode
{
    [InspectorName("Aim On Start")] AimOnStart = 0,
    [InspectorName("Aim On Burst")] AimOnBurst = 1,
    [InspectorName("Aim Continuous")] AimContinuous = 2
}

public struct DirectedWaveAttackAimState
{
    private bool hasDirection;
    public Vector3 Direction { get; private set; }

    public static bool RequiresBurstWarning(DirectedWaveAttackAimMode mode, EnemyBurstAttackSettings profile)
    {
        if (mode != DirectedWaveAttackAimMode.AimOnBurst || profile == null)
            return false;
        for (int i = 0; i < profile.PatternCount; i++)
            if (!profile.GetPattern(i).RepeatBurst)
                return true;
        return false;
    }

    public Vector3 ResolveDirection(Vector3 origin, Vector3 target, bool refresh)
    {
        if (!hasDirection || refresh)
        {
            Direction = target - origin;
            Direction = Direction.sqrMagnitude < 0.0001f ? Vector3.down : Direction.normalized;
            hasDirection = true;
        }
        return Direction;
    }

    public bool TryFire(Enemy enemy, IWaveAttackExecutor executor,
        EnemyBurstAttackSettings pattern, Vector3 target, bool refresh)
    {
        bool acquire = !hasDirection || refresh;
        if (UsesEmissionAim(pattern) && executor is IEnemyEmissionAimAttackExecutor emissionExecutor)
        {
            hasDirection = true;
            return emissionExecutor.TryFireWithLockedEmissionAim(target, pattern, acquire);
        }
        Vector3 origin = executor is IEnemyLockedAimAttackExecutor lockedExecutor
            ? lockedExecutor.GetWaveAimOrigin(pattern) : enemy.transform.position;
        Vector3 direction = ResolveDirection(origin, target, refresh);
        return executor is IEnemyLockedAimAttackExecutor aimedExecutor
            ? aimedExecutor.TryFireInAimedDirection(direction, pattern)
            : executor.TryFireAt(enemy.transform.position + direction, pattern);
    }

    private static bool UsesEmissionAim(EnemyBurstAttackSettings settings)
    {
        if (settings == null) return false;
        for (int i = 0; i < settings.PatternCount; i++)
        {
            var shooting = settings.GetPattern(i).Shooting;
            if ((shooting.EmissionLayout.Type == EnemyEmissionLayoutType.Circle || shooting.EmissionLayout.IsLinear)
                || !shooting.EmissionOrigin.IsDefault) return true;
        }
        return false;
    }
}

public enum DirectedWaveFlyThroughReturnMode
{
    EntrancePath,
    ReverseDivePath,
    TeleportPosition
}

public enum DirectedWaveDiveTargetMode
{
    FlyPastPlayer,
    StopAtPlayerRadius
}

public enum DirectedWaveBurstSettingsSource
{
    EnemySettings,
    WaveOverride
}

[System.Serializable]
public sealed partial class DirectedWaveAttackSettings
{
    private const int CurrentSerializedVersion = 12;

    [System.NonSerialized] private bool hasRuntimeProjectileBaseSpeedOverride;
    [System.NonSerialized] private float runtimeProjectileBaseSpeedOverride;
    [System.NonSerialized] private float runtimeAttackSpeedMultiplier = 1f;
    public float RuntimeAttackSpeedMultiplier => runtimeAttackSpeedMultiplier;
    public void CopyRuntimeOverridesFrom(DirectedWaveAttackSettings source)
    {
        runtimeAttackSpeedMultiplier = source.runtimeAttackSpeedMultiplier;
        if (source.HasRuntimeProjectileBaseSpeedOverride)
            SetRuntimeProjectileBaseSpeedOverride(source.RuntimeProjectileBaseSpeedOverride,
                source.RuntimeProjectileBaseSpeedRandom, source.RuntimeProjectileBaseSpeedRandomizeOn);
    }
    [System.NonSerialized] private RandomFloatRange runtimeProjectileBaseSpeedRandom;
    [System.NonSerialized] private EnemySpeedRandomizeOn runtimeProjectileBaseSpeedRandomizeOn = EnemySpeedRandomizeOn.PerProjectile;
    public RandomFloatRange RuntimeProjectileBaseSpeedRandom => runtimeProjectileBaseSpeedRandom;
    public EnemySpeedRandomizeOn RuntimeProjectileBaseSpeedRandomizeOn => runtimeProjectileBaseSpeedRandomizeOn;

    // Kept to preserve already serialized wave prefabs. The component's enabled
    // state now determines whether post-formation attacks run.
    [SerializeField, HideInInspector] private bool isEnabled;
    [SerializeField, HideInInspector, FormerlySerializedAs("attackType")]
    private DirectedWaveAttackType legacyAttackType =
        DirectedWaveAttackType.ShootFromFormation;

    [Header("Attack Start Delay")]
    [SerializeField, InspectorName("Delay Attack Start")]
    private bool useAttackStartDelay;
    [SerializeField, InspectorName("Attack Start Delay")]
    [Randomizable(nameof(attackStartDelayRandom), 0f, EnemyNumericScopes.None, EnemyNumericRandomizeOn.PerAttack)]
    private float attackStartDelay = 1f;

    [Header("Attack")]
    [SerializeField] private DirectedWaveAttackFireMode fireMode =
        DirectedWaveAttackFireMode.Aimed;
    [SerializeField] private EnemyStationaryFireSettings stationaryFireSettings = new EnemyStationaryFireSettings();
    [SerializeField, Tooltip("Aim On Start locks direction for the entire attack. Aim On Burst refreshes it at the first shot of each burst. Aim Continuous tracks the player and aims again for every shot.")]
    private DirectedWaveAttackAimMode aimMode;
    [SerializeField, Range(0f, 180f), Tooltip(
        "Half-angle of the forward sector. The enemy fires only when the player is within this many degrees of transform up.")]
    private float forwardFireHalfAngle = 15f;

    [Header("Movement")]
    [SerializeField] private DirectedWaveAttackMovementMode movementMode =
        DirectedWaveAttackMovementMode.None;

    [SerializeField, HideInInspector] private int serializedVersion =
        CurrentSerializedVersion;

    [Header("Scheduling")]
    [SerializeField] [Randomizable(nameof(attacksPerEnemyPerCycleRandom), 1f, EnemyNumericScopes.None, EnemyNumericRandomizeOn.PerAttack)]
    private int attacksPerEnemyPerCycle = 1;
    [SerializeField] [Randomizable(nameof(attacksPerSecondRandom), .01f, EnemyNumericScopes.None, EnemyNumericRandomizeOn.PerShot)]
    private float attacksPerSecond = 1f;
    [SerializeField] private DirectedWaveAttackOrderSettings attackOrder = new();
    public DirectedWaveAttackOrderSettings AttackOrder => attackOrder;
    public bool UsesAttackOrder => attackOrder != null && attackOrder.enabled;

    [Header("Sequential Scheduling")]
    [SerializeField, InspectorName("Wait For Previous Attack")]
    private bool waitForPreviousAttack;
    [SerializeField, InspectorName("Delay After Attack")]
    [Randomizable(nameof(delayAfterAttackRandom), 0f, EnemyNumericScopes.None, EnemyNumericRandomizeOn.PerShot)]
    private float delayAfterAttack = 1f;

    [Header("Attack Pattern")]
    [SerializeField, InspectorName("Attack Settings Source"), Tooltip(
        "Enemy Settings uses the attack pattern configured on each enemy. "
        + "Wave Override uses the shared values below.")]
    private DirectedWaveBurstSettingsSource burstSettingsSource =
        DirectedWaveBurstSettingsSource.EnemySettings;
    [SerializeField, Tooltip(
        "When Enemy Settings is selected, replaces only each enemy's Attack Cooldown. All other attack pattern values remain on the enemy.")]
    private bool overrideEnemyAttackCooldown;
    [SerializeField, Randomizable(nameof(enemyAttackCooldownRandom), 0f), Tooltip(
        "Used only when Enemy Settings is selected and Override Enemy Attack Cooldown is enabled.")]
    private float enemyAttackCooldown = 1f;
    [SerializeField, HideInInspector] private RandomFloatRange enemyAttackCooldownRandom = new();
    public bool OverridesEnemyAttackCooldown => UsesEnemyBurstSettings && overrideEnemyAttackCooldown;
    public float EnemyAttackCooldown => enemyAttackCooldown;
    public RandomFloatRange EnemyAttackCooldownRandom => enemyAttackCooldownRandom ??= new();
    [SerializeField, Tooltip(
        "Used only when Burst Settings Source is Wave Override.")]
    [InspectorName("Wave Attack Pattern")]
    private EnemyBurstAttackSettings waveBurstSettings =
        new EnemyBurstAttackSettings();
    [SerializeField, HideInInspector, FormerlySerializedAs("burstShotCount")]
    private int legacyBurstShotCount = 1;
    [SerializeField, HideInInspector, FormerlySerializedAs("burstShotInterval")]
    private float legacyBurstShotInterval = 0.15f;

    [Header("Dive")]
    [SerializeField, Min(0f)] private float minDiveDepth = 1.5f;
    [SerializeField, Min(0f)] private float maxDiveDepth = 2.5f;
    [SerializeField, Min(0.01f)] private float minDiveSpeed = 4f;
    [SerializeField, Min(0.01f)] private float maxDiveSpeed = 6f;
    [SerializeField, Min(0f), Tooltip("Minimum time in game seconds for the Move To Player approach, including movement speed bonuses. Zero disables this limit.")]
    private float minimumDiveDuration;
    [SerializeField, Min(0f), Tooltip("Maximum actual Move To Player approach speed in world units per game second, including movement speed bonuses and the movement curve. Zero disables this limit.")]
    private float maximumDiveSpeed;
    [SerializeField] private AnimationCurve diveSpeedCurve =
        AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    [Header("Fly Through Dive")]
    [SerializeField, Min(0.01f)] private float flyThroughApproachSpeed = 6f;
    [SerializeField, Min(0f)] private float flyThroughExitPadding = 0.5f;
    [SerializeField] private DirectedWaveFlyThroughReturnMode
        flyThroughReturnMode = DirectedWaveFlyThroughReturnMode.EntrancePath;
    [SerializeField, HideInInspector]
    private bool useFlyThroughReturnTeleport;
    [SerializeField, Tooltip(
        "World coordinate where the enemy appears immediately after leaving the camera view before returning along the reverse dive path.")]
    private Vector2 flyThroughReturnTeleportPosition = new(0f, 7f);
    [SerializeField, Min(0f), Tooltip(
        "Per-enemy cooldown that starts after the complete fly-through, teleport and return have finished.")]
    private float flyThroughDiveCooldown = 1f;

    [Header("Dive Preparation")]
    [SerializeField, InspectorName("Use Preparation")]
    private bool useDivePreparation;
    [SerializeField, Min(0f), InspectorName("Preparation Distance")]
    private float divePreparationDistance = 0.75f;
    [SerializeField, Min(0.01f), InspectorName("Preparation Duration")]
    private float divePreparationDuration = 0.2f;
    [SerializeField, InspectorName("Preparation Speed Curve")]
    private AnimationCurve divePreparationSpeedCurve =
        AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    [Header("Dive Target")]
    [SerializeField] private DirectedWaveDiveTargetMode diveTargetMode =
        DirectedWaveDiveTargetMode.FlyPastPlayer;
    [SerializeField, Min(0f)] private float playerStandoffRadius = 2f;

    [Header("Dive Scheduling")]
    [SerializeField] private DirectedWaveDiveSchedulingMode diveSchedulingMode =
        DirectedWaveDiveSchedulingMode.WaitForReturn;

    [Header("Return")]
    [SerializeField, Min(0.01f)] private float returnSpeedMultiplier = 1f;
    [SerializeField] private AnimationCurve returnSpeedCurve =
        AnimationCurve.Linear(0f, 0f, 1f, 1f);

    public bool IsEnabled => true;
    public void CopySchedulingFrom(DirectedWaveAttackSettings source)
    {
        useAttackStartDelay = source.useAttackStartDelay; attackStartDelay = source.attackStartDelay;
        attacksPerEnemyPerCycle = source.attacksPerEnemyPerCycle; attacksPerSecond = source.attacksPerSecond;
        waitForPreviousAttack = source.waitForPreviousAttack; delayAfterAttack = source.delayAfterAttack;
        attackOrder ??= new DirectedWaveAttackOrderSettings(); attackOrder.CopyFrom(source.attackOrder);
        CopyNumericFrom(source);
    }
    // One inner Sequence step consumes one already granted outer dispatch.
    // Burst/Child/Projectile timing remains authored on the attack profile.
    public void UseSingleDispatchScheduling()
    {
        useAttackStartDelay = false; attacksPerEnemyPerCycle = 1;
        waitForPreviousAttack = true; delayAfterAttack = 0f;
        attackOrder = new DirectedWaveAttackOrderSettings();
        attackStartDelayRandom = new(); attacksPerEnemyPerCycleRandom = new();
        delayAfterAttackRandom = new();
        movementMode = DirectedWaveAttackMovementMode.None;
    }
    public void ScaleSequenceScheduling(float multiplier)
    {
        multiplier = Mathf.Max(.01f, multiplier);
        runtimeAttackSpeedMultiplier *= multiplier;
        attackStartDelay /= multiplier;
        attacksPerSecond *= multiplier;
        delayAfterAttack /= multiplier;
        enemyAttackCooldown /= multiplier;
        attackStartDelayRandom?.Scale(1f / multiplier); attacksPerSecondRandom?.Scale(multiplier); delayAfterAttackRandom?.Scale(1f / multiplier);
        EnemyAttackCooldownRandom.Scale(1f / multiplier);
        if (attackOrder != null) attackOrder.attackIntervalBetweenEnemies /= multiplier;
    }
    public float AttackStartDelay => useAttackStartDelay
        ? Mathf.Max(0f, attackStartDelay)
        : 0f;
    public DirectedWaveAttackFireMode FireMode => fireMode;
    public EnemyStationaryFireSettings StationaryFireSettings => stationaryFireSettings;
    public DirectedWaveAttackAimMode AimMode => aimMode;
    public bool HasFireMode => fireMode != DirectedWaveAttackFireMode.None;
    public DirectedWaveAttackMovementMode MovementMode => movementMode;
    public bool RequiresPlayerTarget =>
        fireMode == DirectedWaveAttackFireMode.Aimed
        || fireMode == DirectedWaveAttackFireMode.ForwardWhenPlayerAhead
        || UsesDiveMovement;
    public float ForwardFireHalfAngle => Mathf.Clamp(
        forwardFireHalfAngle,
        0f,
        180f);
    public bool MovesToPlayer =>
        movementMode == DirectedWaveAttackMovementMode.MoveToPlayer;
    public bool UsesFlyThroughDive =>
        movementMode == DirectedWaveAttackMovementMode.FlyThroughDive;
    public bool UsesDiveMovement =>
        movementMode != DirectedWaveAttackMovementMode.None;
    public int AttacksPerEnemyPerCycle => Mathf.Max(1, attacksPerEnemyPerCycle);
    public float AttacksPerSecond => Mathf.Max(0.01f, attacksPerSecond);
    public bool WaitsForPreviousAttack => UsesAttackOrder ? attackOrder.waitForPreviousEnemy : waitForPreviousAttack;
    public float DelayAfterAttack => Mathf.Max(0f, delayAfterAttack);
    public bool UsesEnemyBurstSettings =>
        burstSettingsSource == DirectedWaveBurstSettingsSource.EnemySettings;
    public bool HasRuntimeProjectileBaseSpeedOverride =>
        hasRuntimeProjectileBaseSpeedOverride;
    public float RuntimeProjectileBaseSpeedOverride =>
        runtimeProjectileBaseSpeedOverride;
    public float ResolveAttackCooldown(float sourceCooldown)
    {
        return UsesEnemyBurstSettings && overrideEnemyAttackCooldown
            ? Mathf.Max(0f, enemyAttackCooldown)
            : Mathf.Max(0f, sourceCooldown);
    }
    public EnemyBurstAttackSettings WaveBurstSettings => waveBurstSettings;
    public float ReturnSpeedMultiplier => Mathf.Max(0.01f, returnSpeedMultiplier);
    public float FlyThroughApproachSpeed => Mathf.Max(
        0.01f,
        flyThroughApproachSpeed);
    public float FlyThroughExitPadding => Mathf.Max(0f, flyThroughExitPadding);
    public DirectedWaveFlyThroughReturnMode FlyThroughReturnMode =>
        flyThroughReturnMode;
    public Vector3 GetFlyThroughReturnTeleportPosition(float worldZ)
    {
        return new Vector3(
            flyThroughReturnTeleportPosition.x,
            flyThroughReturnTeleportPosition.y,
            worldZ);
    }
    public float FlyThroughDiveCooldown => Mathf.Max(0f, flyThroughDiveCooldown);
    public bool UsesDivePreparation => useDivePreparation
        && DivePreparationDistance > 0.0001f;
    public float DivePreparationDistance => Mathf.Max(0f, divePreparationDistance);
    public float DivePreparationDuration => Mathf.Max(
        0.01f,
        divePreparationDuration);
    public AnimationCurve DivePreparationSpeedCurve => divePreparationSpeedCurve;
    public AnimationCurve DiveSpeedCurve => diveSpeedCurve;
    public float MinimumDiveDuration => Mathf.Max(0f, minimumDiveDuration);
    public float MaximumDiveSpeed => Mathf.Max(0f, maximumDiveSpeed);
    public AnimationCurve ReturnSpeedCurve => returnSpeedCurve;
    public DirectedWaveDiveTargetMode DiveTargetMode => diveTargetMode;
    public float PlayerStandoffRadius => Mathf.Max(0f, playerStandoffRadius);
    public bool AllowsConcurrentMovements =>
        diveSchedulingMode == DirectedWaveDiveSchedulingMode.StartNextWhileReturning;

    public bool IsPlayerInForwardFireSector(
        Vector3 enemyPosition,
        Vector2 forwardDirection,
        Vector3 playerPosition,
        float? halfAngleOverride = null)
    {
        Vector2 directionToPlayer = new(
            playerPosition.x - enemyPosition.x,
            playerPosition.y - enemyPosition.y);
        if (directionToPlayer.sqrMagnitude < 0.0001f)
            return true;

        if (forwardDirection.sqrMagnitude < 0.0001f)
            return false;

        float minimumDot = Mathf.Cos(
            (halfAngleOverride ?? ForwardFireHalfAngle) * Mathf.Deg2Rad);
        return Vector2.Dot(
            forwardDirection.normalized,
            directionToPlayer.normalized) >= minimumDot;
    }

    public float GetRandomDiveDepth()
    {
        return Random.Range(
            Mathf.Min(minDiveDepth, maxDiveDepth),
            Mathf.Max(minDiveDepth, maxDiveDepth));
    }

    public float GetRandomDiveSpeed()
    {
        return Random.Range(
            Mathf.Min(minDiveSpeed, maxDiveSpeed),
            Mathf.Max(minDiveSpeed, maxDiveSpeed));
    }

    public void CopyFrom(DirectedWaveAttackSettings source)
    {
        if (source == null || ReferenceEquals(source, this))
            return;

        CopyNumericFrom(source);
        hasRuntimeProjectileBaseSpeedOverride = false;
        runtimeProjectileBaseSpeedOverride = 0f; runtimeProjectileBaseSpeedRandom = null;
        runtimeAttackSpeedMultiplier = 1f;
        source.Validate();
        isEnabled = source.isEnabled;
        legacyAttackType = source.legacyAttackType;
        useAttackStartDelay = source.useAttackStartDelay;
        attackStartDelay = source.attackStartDelay;
        fireMode = source.fireMode;
        stationaryFireSettings ??= new EnemyStationaryFireSettings();
        stationaryFireSettings.CopyFrom(source.stationaryFireSettings);
        aimMode = source.aimMode;
        forwardFireHalfAngle = source.forwardFireHalfAngle;
        movementMode = source.movementMode;
        attacksPerEnemyPerCycle = source.attacksPerEnemyPerCycle;
        attacksPerSecond = source.attacksPerSecond;
        attackOrder ??= new DirectedWaveAttackOrderSettings();
        attackOrder.CopyFrom(source.attackOrder);
        waitForPreviousAttack = source.waitForPreviousAttack;
        delayAfterAttack = source.delayAfterAttack;
        burstSettingsSource = source.burstSettingsSource;
        overrideEnemyAttackCooldown = source.overrideEnemyAttackCooldown;
        enemyAttackCooldown = source.enemyAttackCooldown;
        EnemyAttackCooldownRandom.CopyFrom(source.EnemyAttackCooldownRandom);
        waveBurstSettings ??= new EnemyBurstAttackSettings();
        if (source.waveBurstSettings != null)
            waveBurstSettings.CopyFrom(source.waveBurstSettings);
        else
            waveBurstSettings = new EnemyBurstAttackSettings();

        legacyBurstShotCount = source.legacyBurstShotCount;
        legacyBurstShotInterval = source.legacyBurstShotInterval;
        minDiveDepth = source.minDiveDepth;
        maxDiveDepth = source.maxDiveDepth;
        minDiveSpeed = source.minDiveSpeed;
        maxDiveSpeed = source.maxDiveSpeed;
        minimumDiveDuration = source.minimumDiveDuration;
        maximumDiveSpeed = source.maximumDiveSpeed;
        diveSpeedCurve = CloneCurve(source.diveSpeedCurve);
        flyThroughApproachSpeed = source.flyThroughApproachSpeed;
        flyThroughExitPadding = source.flyThroughExitPadding;
        flyThroughReturnMode = source.flyThroughReturnMode;
        useFlyThroughReturnTeleport = source.useFlyThroughReturnTeleport;
        flyThroughReturnTeleportPosition = source.flyThroughReturnTeleportPosition;
        flyThroughDiveCooldown = source.flyThroughDiveCooldown;
        useDivePreparation = source.useDivePreparation;
        divePreparationDistance = source.divePreparationDistance;
        divePreparationDuration = source.divePreparationDuration;
        divePreparationSpeedCurve = CloneCurve(source.divePreparationSpeedCurve);
        diveTargetMode = source.diveTargetMode;
        playerStandoffRadius = source.playerStandoffRadius;
        diveSchedulingMode = source.diveSchedulingMode;
        returnSpeedMultiplier = source.returnSpeedMultiplier;
        returnSpeedCurve = CloneCurve(source.returnSpeedCurve);
        serializedVersion = CurrentSerializedVersion;
        Validate();
    }

    public void SetAttacksPerSecond(float value)
    {
        attacksPerSecond = Mathf.Max(0.01f, value);
        if (attacksPerSecondRandom != null) attacksPerSecondRandom.enabled = false;
    }

    // The value belongs to a resolved wave copy and must never be serialized back
    // into the enemy or projectile prefab.
    public void SetRuntimeProjectileBaseSpeedOverride(float speed, RandomFloatRange random = null,
        EnemySpeedRandomizeOn randomizeOn = EnemySpeedRandomizeOn.PerProjectile)
    {
        hasRuntimeProjectileBaseSpeedOverride = true;
        runtimeProjectileBaseSpeedOverride = Mathf.Max(0.01f, speed);
        runtimeProjectileBaseSpeedRandom = random; runtimeProjectileBaseSpeedRandomizeOn = randomizeOn;
    }

    public void Validate()
    {
        attackOrder ??= new DirectedWaveAttackOrderSettings();
        stationaryFireSettings ??= new EnemyStationaryFireSettings();
        MigrateLegacySettings();

        attacksPerEnemyPerCycle = Mathf.Max(1, attacksPerEnemyPerCycle);
        attacksPerSecond = Mathf.Max(0.01f, attacksPerSecond);
        attackStartDelay = Mathf.Max(0f, attackStartDelay);
        forwardFireHalfAngle = Mathf.Clamp(forwardFireHalfAngle, 0f, 180f);
        delayAfterAttack = Mathf.Max(0f, delayAfterAttack);
        enemyAttackCooldown = Mathf.Max(0f, enemyAttackCooldown);
        waveBurstSettings ??= new EnemyBurstAttackSettings();
        waveBurstSettings.Validate();
        minDiveDepth = Mathf.Max(0f, minDiveDepth);
        maxDiveDepth = Mathf.Max(minDiveDepth, maxDiveDepth);
        minDiveSpeed = Mathf.Max(0.01f, minDiveSpeed);
        maxDiveSpeed = Mathf.Max(minDiveSpeed, maxDiveSpeed);
        minimumDiveDuration = Mathf.Max(0f, minimumDiveDuration);
        maximumDiveSpeed = Mathf.Max(0f, maximumDiveSpeed);
        flyThroughApproachSpeed = Mathf.Max(0.01f, flyThroughApproachSpeed);
        flyThroughExitPadding = Mathf.Max(0f, flyThroughExitPadding);
        flyThroughDiveCooldown = Mathf.Max(0f, flyThroughDiveCooldown);
        divePreparationDistance = Mathf.Max(0f, divePreparationDistance);
        divePreparationDuration = Mathf.Max(0.01f, divePreparationDuration);
        playerStandoffRadius = Mathf.Max(0f, playerStandoffRadius);
        returnSpeedMultiplier = Mathf.Max(0.01f, returnSpeedMultiplier);

        if (diveSpeedCurve == null || diveSpeedCurve.length == 0)
            diveSpeedCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

        if (divePreparationSpeedCurve == null
            || divePreparationSpeedCurve.length == 0)
        {
            divePreparationSpeedCurve = AnimationCurve.EaseInOut(
                0f,
                0f,
                1f,
                1f);
        }

        if (returnSpeedCurve == null || returnSpeedCurve.length == 0)
            returnSpeedCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);
    }

    private void MigrateLegacySettings()
    {
        if (serializedVersion < 1)
        {
            switch (legacyAttackType)
            {
                case DirectedWaveAttackType.DiveAndShoot:
                    fireMode = DirectedWaveAttackFireMode.Aimed;
                    movementMode = DirectedWaveAttackMovementMode.MoveToPlayer;
                    break;

                case DirectedWaveAttackType.ShootForward:
                    fireMode = DirectedWaveAttackFireMode.Stationary;
                    movementMode = DirectedWaveAttackMovementMode.None;
                    break;

                default:
                    fireMode = DirectedWaveAttackFireMode.Aimed;
                    movementMode = DirectedWaveAttackMovementMode.None;
                    break;
            }

            serializedVersion = 1;
        }

        waveBurstSettings ??= new EnemyBurstAttackSettings();
        if (serializedVersion < 2)
        {
            waveBurstSettings.ConfigureLegacySingleAttack(
                legacyBurstShotCount,
                0f,
                legacyBurstShotInterval);
            burstSettingsSource = DirectedWaveBurstSettingsSource.WaveOverride;
            serializedVersion = 2;
        }

        if (serializedVersion < 3)
        {
            waveBurstSettings.Validate();
            serializedVersion = 3;
        }

        if (serializedVersion < 11)
        {
            waveBurstSettings.Validate();
            useAttackStartDelay = waveBurstSettings.UsesAttackStartDelay;
            attackStartDelay = waveBurstSettings.AttackStartDelay;
            if (serializedVersion < 5)
            {
                flyThroughApproachSpeed = Mathf.Max(0.01f, minDiveSpeed);
                flyThroughExitPadding = 0.5f;
            }
            if (serializedVersion < 6)
            {
                useDivePreparation = false;
                divePreparationDistance = 0.75f;
                divePreparationDuration = 0.2f;
                divePreparationSpeedCurve = AnimationCurve.EaseInOut(
                    0f,
                    0f,
                    1f,
                    1f);
            }
            if (serializedVersion < 7)
            {
                flyThroughReturnTeleportPosition = new Vector2(0f, 7f);
                flyThroughDiveCooldown = 1f;
            }
            if (serializedVersion < 8)
                useFlyThroughReturnTeleport = false;
            if (serializedVersion < 9)
            {
                flyThroughReturnMode = useFlyThroughReturnTeleport
                    ? DirectedWaveFlyThroughReturnMode.TeleportPosition
                    : DirectedWaveFlyThroughReturnMode.EntrancePath;
            }
            if (serializedVersion < 10)
            {
                overrideEnemyAttackCooldown = false;
                enemyAttackCooldown = 1f;
            }
            if (serializedVersion < 11)
                forwardFireHalfAngle = 15f;
            serializedVersion = 11;
        }
        if (serializedVersion < 12)
        {
            if (fireMode == DirectedWaveAttackFireMode.Stationary)
                stationaryFireSettings.PreserveLegacyForward();
            serializedVersion = CurrentSerializedVersion;
        }
    }

    private static AnimationCurve CloneCurve(AnimationCurve source)
    {
        if (source == null || source.length == 0)
            return null;

        AnimationCurve copy = new AnimationCurve(source.keys)
        {
            preWrapMode = source.preWrapMode,
            postWrapMode = source.postWrapMode
        };
        return copy;
    }
}

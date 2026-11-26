using System;
using UnityEngine;

[Serializable]
internal sealed class TimedRunActivity { public bool active; public float remaining; }

public partial class PhantomPhaseActiveAbility
{
    protected override string CaptureRunActivity() => JsonUtility.ToJson(new TimedRunActivity
        { active = isPhased, remaining = Mathf.Max(0, runPhaseUntil - Time.time) });
    protected override void RestoreRunActivity(string json)
    {
        if (string.IsNullOrEmpty(json)) return;
        var state = JsonUtility.FromJson<TimedRunActivity>(json);
        if (!state.active) { EndPhase(false); return; }
        Activate(owner);
        if (AuthoredAbilityMode != UltimateAbilityMode.Toggle)
        {
            if (phaseCoroutine != null) StopCoroutine(phaseCoroutine);
            runPhaseUntil = Time.time + state.remaining;
            phaseCoroutine = StartCoroutine(PhaseTimer());
        }
    }
}
public partial class MissingHealthActive
{
    protected override string CaptureRunActivity() => JsonUtility.ToJson(new TimedRunActivity
        { active = handler != null, remaining = Mathf.Max(0, runBuffUntil - Time.time) });
    protected override void RestoreRunActivity(string json)
    {
        if (string.IsNullOrEmpty(json)) return;
        var state = JsonUtility.FromJson<TimedRunActivity>(json);
        if (!state.active || state.remaining <= 0) return;
        Activate(owner);
        if (buffRoutine != null) StopCoroutine(buffRoutine);
        runBuffUntil = Time.time + state.remaining;
        buffRoutine = StartCoroutine(BuffRoutine());
    }
}
public partial class ConvertToHealthAbility
{
    protected override string CaptureRunActivity() => JsonUtility.ToJson(new TimedRunActivity
        { active = conversionSubscribed, remaining = Mathf.Max(0, runConversionUntil - Time.time) });
    protected override void RestoreRunActivity(string json)
    {
        if (string.IsNullOrEmpty(json)) return;
        var state = JsonUtility.FromJson<TimedRunActivity>(json);
        if (!state.active || state.remaining <= 0) return;
        if (ship == null) Init(owner);
        if (activeRoutine != null) ship.StopCoroutine(activeRoutine);
        SubscribeConversion();
        runConversionUntil = Time.time + state.remaining;
        activeRoutine = ship.StartCoroutine(AbilityRoutine());
    }
}
public partial class BlackHoleActive
{
    protected override string CaptureRunActivity() => JsonUtility.ToJson(new TimedRunActivity
        { active = IsActive, remaining = Mathf.Max(0, activeUntil - Time.time) });
    protected override void RestoreRunActivity(string json)
    {
        if (string.IsNullOrEmpty(json)) return;
        var state = JsonUtility.FromJson<TimedRunActivity>(json);
        if (state.active && state.remaining > 0)
        {
            if (!active) Activate(owner);
            if (active) activeUntil = Time.time + state.remaining;
        }
    }
}
public sealed partial class OrbitPassiveAbility
{
    [Serializable] private sealed class RunOrbit { public float angle, heldTime, intensity, start; public bool held; }
    public override string CaptureRunState() => JsonUtility.ToJson(new RunOrbit
        { angle = angle, heldTime = heldTime, intensity = intensity, start = holdStartIntensity, held = isHeld });
    public override void RestoreRunState(string json)
    {
        var state = JsonUtility.FromJson<RunOrbit>(json);
        angle = state.angle; heldTime = state.heldTime; intensity = state.intensity;
        holdStartIntensity = state.start; isHeld = state.held;
        if (satellites != null) PositionSatellites();
    }
}
public sealed partial class ChronosEchoPassiveAbility
{
    [Serializable] private sealed class RunEcho { public float sample, cooldown; public Vector3[] positions; public float[] ages; }
    public override string CaptureRunState()
    {
        var state = new RunEcho { sample = sampleTimer, cooldown = cooldownTimer,
            positions = new Vector3[snapshots.Count], ages = new float[snapshots.Count] };
        int i = 0;
        foreach (var snapshot in snapshots) { state.positions[i] = snapshot.Position; state.ages[i++] = Time.time - snapshot.Time; }
        return JsonUtility.ToJson(state);
    }
    public override void RestoreRunState(string json)
    {
        var state = JsonUtility.FromJson<RunEcho>(json);
        sampleTimer = state.sample; cooldownTimer = state.cooldown; snapshots.Clear();
        for (int i = 0; i < state.positions.Length; i++) snapshots.Enqueue(new EchoSnapshot
            { Position = state.positions[i], Time = Time.time - state.ages[i] });
    }
}
public sealed partial class CrossfireCompanionWeaponsPassiveAbility
{
    [Serializable] private sealed class RunShots { public int left, right; }
    public override string CaptureRunState() => JsonUtility.ToJson(new RunShots { left = leftShotCount, right = rightShotCount });
    public override void RestoreRunState(string json)
    { var state = JsonUtility.FromJson<RunShots>(json); leftShotCount = state.left; rightShotCount = state.right; }
}
public partial class TailCreateAbility
{
    [Serializable] private sealed class RunTails { public int count; public WeaponRunState[] weapons; }
    protected override string CaptureRunActivity()
    {
        var state = new RunTails { count = tailsCreated, weapons = new WeaponRunState[createdTailWeapons.Count] };
        for (int i = 0; i < createdTailWeapons.Count; i++) state.weapons[i] = createdTailWeapons[i].CaptureRunState(string.Empty);
        return JsonUtility.ToJson(state);
    }
    protected override void RestoreRunActivity(string json)
    {
        if (string.IsNullOrEmpty(json)) return;
        var state = JsonUtility.FromJson<RunTails>(json);
        if (state.count < 0 || state.count > 100) throw new ArgumentException("Invalid tail count.");
        while (tailsCreated < state.count) CreateRunTail();
        if (state.weapons.Length != createdTailWeapons.Count) throw new ArgumentException("Tail equipment changed.");
        for (int i = 0; i < state.weapons.Length; i++) createdTailWeapons[i].RestoreRunState(state.weapons[i]);
    }
}

public partial class CreateBladeAbility
{
    [Serializable] private sealed class RunBlade
    { public bool recording; public float elapsed, wait; public Vector2[] points; }
    protected override string CaptureRunActivity() => JsonUtility.ToJson(new RunBlade { recording = collectCoroutine != null,
        elapsed = runRecordedElapsed, wait = Mathf.Max(0, runSampleWaitUntil - Time.time), points = savedPoints.ToArray() });
    protected override void RestoreRunActivity(string json)
    {
        if (string.IsNullOrEmpty(json)) return;
        var state = JsonUtility.FromJson<RunBlade>(json);
        if (!state.recording) return;
        savedPoints.Clear(); savedPoints.AddRange(state.points); runRecordedElapsed = state.elapsed;
        EnsurePreviewLine(); UpdatePreviewLine(); BeginAbilityRestrictions(owner);
        collectCoroutine = StartCoroutine(ResumeBladeRun(state.wait));
    }
    private System.Collections.IEnumerator ResumeBladeRun(float wait)
    {
        yield return new WaitForSeconds(wait);
        runRecordedElapsed += sampleInterval;
        yield return CollectPoints(owner);
        SpawnBlade(owner); HidePreviewLine(); EndAbilityRestrictions(); collectCoroutine = null;
    }
}
public sealed partial class TwinCloneFleetActiveAbility
{
    [Serializable] private sealed class RunFleet { public bool active; public int next; public float wait; }
    protected override string CaptureRunActivity() => JsonUtility.ToJson(new RunFleet { active = spawnRoutine != null,
        next = runNextClone, wait = Mathf.Max(0, runNextCloneAt - Time.time) });
    protected override void RestoreRunActivity(string json)
    {
        if (string.IsNullOrEmpty(json)) return;
        var state = JsonUtility.FromJson<RunFleet>(json);
        if (!state.active) return;
        runNextClone = state.next; spawnRoutine = StartCoroutine(ResumeFleetRun(state.wait));
    }
    private System.Collections.IEnumerator ResumeFleetRun(float wait)
    { yield return new WaitForSeconds(wait); yield return SpawnFleet(owner); }
}
public sealed partial class CrossfireEdgePatrolActiveAbility
{
    [Serializable] private sealed class RunPatrolState
    {
        public bool active, initialized, approachComplete;
        public float elapsed, approachElapsed, approachDuration;
        public float leftProgress = .5f, rightProgress = .5f, leftDirection = 1, rightDirection = -1;
        public Vector3 leftStart, rightStart;
        public Quaternion leftRotation, rightRotation;
    }
    protected override string CaptureRunActivity() => JsonUtility.ToJson(patrolRoutine != null ? runPatrol : new RunPatrolState());
    protected override void RestoreRunActivity(string json)
    {
        if (string.IsNullOrEmpty(json)) return;
        var state = JsonUtility.FromJson<RunPatrolState>(json);
        if (!state.active) return;
        var companions = ResolveCompanions(owner); var camera = ResolveCamera();
        if (companions == null || camera == null || !companions.TryEnterEdgePatrol(out _, out _)) return;
        activeCompanions = companions; runPatrol = state; patrolRoutine = StartCoroutine(ResumePatrolRun(camera));
    }
    private System.Collections.IEnumerator ResumePatrolRun(Camera camera)
    { yield return null; yield return RunPatrol(owner, camera, activeCompanions.LeftWeapon, activeCompanions.RightWeapon); }
}

[Serializable]
internal sealed class RunMirrorState { public bool exists, visible; public WeaponRunState[] weapons; }
public sealed partial class TwinMirrorPassiveAbility
{
    public override string CaptureRunState() => JsonUtility.ToJson(mirror != null
        ? mirror.CaptureRunMirror() : new RunMirrorState());
    public override void RestoreRunState(string json)
    {
        var state = JsonUtility.FromJson<RunMirrorState>(json);
        if (!state.exists)
        {
            if (mirror != null) { mirror.gameObject.SetActive(false); Destroy(mirror.gameObject); mirror = null; }
            return;
        }
        EnsureMirror();
        if (mirror == null) throw new ArgumentException("Mirror prefab is missing.");
        mirror.Configure(owner, container, false, 0f, 0f);
        mirror.RestoreRunMirror(state);
    }
}
public sealed partial class TwinCloneController
{
    internal RunMirrorState CaptureRunMirror()
    {
        var state = new RunMirrorState { exists = true, visible = gameObject.activeSelf, weapons = new WeaponRunState[cloneWeapons.Count] };
        for (int i = 0; i < cloneWeapons.Count; i++) state.weapons[i] = cloneWeapons[i].CaptureRunState(string.Empty);
        return state;
    }
    internal void RestoreRunMirror(RunMirrorState state)
    {
        if (state.weapons.Length != cloneWeapons.Count) throw new ArgumentException("Mirror equipment changed.");
        for (int i = 0; i < cloneWeapons.Count; i++) cloneWeapons[i].RestoreRunState(state.weapons[i]);
        gameObject.SetActive(state.visible);
    }
}

[Serializable]
internal sealed class RunArkanoidState
{
    public bool exists, visible, stasis, respawning, bounced;
    public float stasisTime, tickTime, respawnTime, boostElapsed;
    public Vector3 position;
    public Vector2 direction;
}
public sealed partial class ArkanoidPassiveAbility
{
    public override string CaptureRunState() => JsonUtility.ToJson(ball != null ? ball.CaptureRunState() : new RunArkanoidState());
    public override void RestoreRunState(string json)
    {
        var state = JsonUtility.FromJson<RunArkanoidState>(json);
        if (!state.exists) return;
        if (ball == null)
        {
            bool wasActive = isActive;
            On();
            if (!wasActive) Off();
        }
        if (ball != null) ball.RestoreRunState(state);
    }
}
public sealed partial class ArkanoidBall
{
    internal RunArkanoidState CaptureRunState() => new() { exists = true, visible = gameObject.activeSelf, position = transform.position, direction = direction,
        stasis = isStasisActive, stasisTime = stasisTimer, tickTime = stasisTickTimer,
        respawning = isRespawning, respawnTime = respawnTimer, bounced = hasBouncedFromTop,
        boostElapsed = float.IsPositiveInfinity(bounceBoostElapsed) ? float.MaxValue : bounceBoostElapsed };
    internal void RestoreRunState(RunArkanoidState state)
    {
        gameObject.SetActive(state.visible);
        transform.position = state.position; direction = state.direction;
        isStasisActive = state.stasis; stasisTimer = state.stasisTime; stasisTickTimer = state.tickTime;
        isRespawning = state.respawning; respawnTimer = state.respawnTime; hasBouncedFromTop = state.bounced;
        bounceBoostElapsed = state.boostElapsed;
        if (ballCollider != null) ballCollider.radius = baseColliderRadius * (isStasisActive ? stasisRadiusMultiplier : 1);
        if (rb != null) rb.linearVelocity = isStasisActive || isRespawning ? Vector2.zero : direction * CurrentSpeed;
        SetBallVisible(!isRespawning);
    }
}

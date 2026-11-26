using System;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;

[Serializable]
public struct BattleHazard
{
    public int id, variant;
    public Vector2 position, direction, halfSize;
    public float speed, warningLeft, lifeLeft, angle, spin, health;

    public bool Contains(Vector2 point, NebulaShape shape)
    {
        Vector2 offset = point - position;
        if (shape == NebulaShape.Box)
            return Mathf.Abs(offset.x) <= halfSize.x && Mathf.Abs(offset.y) <= halfSize.y;
        return new Vector2(offset.x / halfSize.x, offset.y / halfSize.y).sqrMagnitude <= 1f;
    }

    public bool IsValid => id > 0 && variant is >= 0 and <= 2
        && float.IsFinite(position.x) && float.IsFinite(position.y)
        && float.IsFinite(direction.x) && float.IsFinite(direction.y)
        && BattleAnomalySettings.InRange(halfSize.x, .1f, 12f)
        && BattleAnomalySettings.InRange(halfSize.y, .03f, 12f)
        && BattleAnomalySettings.InRange(speed, 0f, 20f)
        && BattleAnomalySettings.InRange(warningLeft, 0f, 5f)
        && BattleAnomalySettings.InRange(lifeLeft, 0f, 120f)
        && float.IsFinite(angle) && BattleAnomalySettings.InRange(spin, -360f, 360f)
        && BattleAnomalySettings.InRange(health, 0f, 1000f);
}

[Serializable]
public sealed class BattleAnomalySnapshot
{
    public const int CurrentVersion = 1;
    public int version;
    public BattleAnomalyPlan plan;
    public float nextNebula, nextMeteor, stepRemainder;
    public int nextId, nebulaRolls, meteorRolls, ricochetRolls;
    public SpatialPortalPair portals;
    public float portalLife, portalAge;
    public BattleHazard[] nebulae = Array.Empty<BattleHazard>();
    public BattleHazard[] meteors = Array.Empty<BattleHazard>();

    public bool IsValid()
    {
        if (version != CurrentVersion || plan == null || !plan.HasAnomalies || !plan.IsValid() || nextId < 0
            || !BattleAnomalySettings.InRange(stepRemainder, 0f, BattleAnomalySimulation.StepDuration)
            || !BattleAnomalySettings.InRange(nextNebula, 0f, 60f)
            || !BattleAnomalySettings.InRange(nextMeteor, 0f, 60f)) return false;
        var portalSettings = plan.Find(BattleAnomalyKind.SpatialPortals)?.portals;
        if (portals.Generation < 0
            || !float.IsFinite(portals.Radius)
            || !BattleAnomalySettings.InRange(portalAge, 0f, portalLife)
            || !BattleAnomalySettings.InRange(portalLife, 0f, portalSettings?.lifetime.y ?? 0f)
            || portals.IsActive && (portalSettings == null || portals.Radius != portalSettings.radius
                || portals.Generation == 0 || portals.MaximumLaserPasses != portalSettings.maximumLaserPasses
                || !Unity.Mathematics.math.all(Unity.Mathematics.math.isfinite(portals.First))
                || !Unity.Mathematics.math.all(Unity.Mathematics.math.isfinite(portals.Second))
                || Unity.Mathematics.math.distance(portals.First, portals.Second)
                    < Mathf.Max(portalSettings.radius * 2f, portalSettings.minimumDistance) - .00001f)) return false;
        var ids = new HashSet<int>();
        return ValidateHazards(nebulae, plan.Find(BattleAnomalyKind.Nebulae)?.nebulae.maxActive ?? 0, ids)
            && ValidateHazards(meteors, plan.Find(BattleAnomalyKind.MeteorShower)?.meteors.maxActive ?? 0, ids);
    }

    private bool ValidateHazards(BattleHazard[] hazards, int maximum, HashSet<int> ids)
    {
        if (hazards == null || hazards.Length > maximum) return false;
        foreach (var hazard in hazards)
            if (!hazard.IsValid || hazard.id > nextId || !ids.Add(hazard.id)) return false;
        return true;
    }
}

/// <summary>Shared simulation clock and RNG. Rendering and player interaction are owned by the caller.</summary>
public sealed class BattleAnomalySimulation
{
    public const float StepDuration = 1f / 30f;
    private const float StepTolerance = .000001f;
    private static readonly ProfilerMarker StepMarker = new("BattleAnomalies.Step");
    private readonly BattleAnomalyPlan plan;
    private readonly List<BattleHazard> nebulae;
    private readonly List<BattleHazard> meteors;
    private float nextNebula = .5f, nextMeteor = .75f;
    private int lastId, nebulaRolls, meteorRolls;
    private float stepRemainder;
    public int RicochetRolls;

    public bool ShieldsSuppressed { get; }
    public BattleAnomalySettings ProjectileProtection { get; }
    public NebulaSettings Nebula { get; }
    public MeteorSettings Meteor { get; }
    public SpatialPortalsSettings PortalSettings { get; }
    public SpatialPortalPair Portals { get; private set; }
    private float portalLife, portalAge;
    public float PortalOpacity => Mathf.Clamp01(Mathf.Min(portalAge, portalLife - portalAge) / .4f);
    public IReadOnlyList<BattleHazard> Nebulae => nebulae;
    public IReadOnlyList<BattleHazard> Meteors => meteors;

    public BattleAnomalySimulation(BattleAnomalyPlan plan)
    {
        if (plan == null || !plan.IsValid()) throw new ArgumentException("Invalid battle anomaly plan.", nameof(plan));
        this.plan = plan;
        ShieldsSuppressed = plan.Find(BattleAnomalyKind.ShieldSuppression) != null;
        ProjectileProtection = plan.Find(BattleAnomalyKind.IndestructibleProjectiles);
        Nebula = plan.Find(BattleAnomalyKind.Nebulae)?.nebulae;
        Meteor = plan.Find(BattleAnomalyKind.MeteorShower)?.meteors;
        PortalSettings = plan.Find(BattleAnomalyKind.SpatialPortals)?.portals;
        nebulae = new List<BattleHazard>(Nebula?.maxActive ?? 0);
        meteors = new List<BattleHazard>(Meteor?.maxActive ?? 0);
    }

    public bool BlocksSwitch(Vector2 point)
    {
        if (Nebula == null) return false;
        for (int i = 0; i < nebulae.Count; i++)
            if (nebulae[i].warningLeft <= 0f && nebulae[i].Contains(point, Nebula.shape)) return true;
        return false;
    }

    public void Step(float delta, Rect bounds, Vector2 player)
    {
        if (!(delta > 0f) || Nebula == null && Meteor == null && PortalSettings == null) return;
        PreparePortals(bounds);
        using var marker = StepMarker.Auto();
        stepRemainder += delta;
        while (stepRemainder + StepTolerance >= StepDuration)
        {
            stepRemainder = Mathf.Max(0f, stepRemainder - StepDuration);
            if (Nebula != null) StepNebulae(StepDuration, bounds, player);
            if (Meteor != null) StepMeteors(StepDuration, bounds);
            if (Portals.IsActive)
            {
                portalAge = Mathf.Min(portalAge + StepDuration, portalLife);
                PreparePortals(bounds);
            }
        }
    }

    public void PreparePortals(Rect bounds)
    {
        if (PortalSettings == null) return;
        var pair = Portals;
        if (pair.IsActive && portalAge + .0001f < portalLife
            && pair.Fits(bounds, PortalSettings.boundaryPadding)) return;
        Portals = CreatePortalPair(bounds, pair, out portalLife);
        portalAge = 0f;
    }

    public SpatialPortalPair PredictPortals(Rect bounds, float secondsAhead)
    {
        var pair = Portals;
        if (PortalSettings == null || !(secondsAhead > 0f) || !float.IsFinite(secondsAhead)) return pair;
        float remaining = Mathf.Max(0f, portalLife - portalAge);
        // Preview time stays on the same tick boundaries as the live hazard clock.
        float horizon = Mathf.Floor((secondsAhead + stepRemainder + StepTolerance) / StepDuration) * StepDuration;
        for (int i = 0; horizon + .0001f >= remaining && i < 64; i++)
        {
            horizon -= remaining;
            pair = CreatePortalPair(bounds, pair, out remaining);
            if (!pair.IsActive) break;
        }
        return pair;
    }

    private SpatialPortalPair CreatePortalPair(Rect bounds, in SpatialPortalPair previous, out float lifetime)
    {
        int generation = previous.Generation + 1;
        if (!SpatialPortalPair.TryCreate(bounds, PortalSettings, plan.seed ^ 0x51CA2DE,
                generation, previous, out var next))
        {
            lifetime = 0f;
            return new SpatialPortalPair { Generation = previous.Generation, First = previous.First, Second = previous.Second };
        }
        int roll = 0;
        float seconds = Mathf.Lerp(PortalSettings.lifetime.x, PortalSettings.lifetime.y,
            BattleAnomalyRandom.Unit(unchecked(plan.seed ^ (generation * 0x632BE5AB)), ref roll));
        // First fixed tick at or past the rolled duration. Preserve arbitrary Inspector bounds.
        lifetime = Mathf.Clamp(Mathf.Ceil(seconds / StepDuration) * StepDuration,
            PortalSettings.lifetime.x, PortalSettings.lifetime.y);
        return next;
    }

    private void StepNebulae(float delta, Rect bounds, Vector2 player)
    {
        for (int i = nebulae.Count - 1; i >= 0; i--)
        {
            var hazard = nebulae[i];
            float activeTime = AdvanceWarning(ref hazard, delta);
            hazard.lifeLeft -= activeTime;
            if (hazard.lifeLeft <= 0f) { nebulae.RemoveAt(i); continue; }
            if (activeTime > 0f && Nebula.motion == NebulaMotion.LimitedHoming)
            {
                var desired = player - hazard.position;
                if (desired.sqrMagnitude > .01f)
                {
                    float heading = Mathf.Atan2(hazard.direction.y, hazard.direction.x) * Mathf.Rad2Deg;
                    float wanted = Mathf.Atan2(desired.y, desired.x) * Mathf.Rad2Deg;
                    float updated = Mathf.MoveTowardsAngle(heading, wanted, Nebula.homing * activeTime) * Mathf.Deg2Rad;
                    hazard.direction = new Vector2(Mathf.Cos(updated), Mathf.Sin(updated));
                }
            }
            hazard.position += hazard.direction * (hazard.speed * activeTime);
            nebulae[i] = hazard;
        }
        nextNebula = Mathf.Max(0f, nextNebula - delta);
        if (nextNebula > 0f) return;
        nextNebula = Mathf.Clamp(Nebula.interval + (NebulaUnit() * 2f - 1f) * Nebula.intervalJitter, .25f, 60f);
        if (nebulae.Count >= Nebula.maxActive) return;
        var spots = Nebula.spawnPositions;
        Vector2 spawn = spots != null && spots.Length != 0
            ? spots[(int)(NebulaUnit() * spots.Length)] : new Vector2(NebulaUnit(), .9f);
        Vector2 position = bounds.min + Vector2.Scale(spawn, bounds.size);
        float radius = Mathf.Lerp(Nebula.size.x, Nebula.size.y, NebulaUnit()) * .5f;
        Vector2 direction = player - position;
        nebulae.Add(new BattleHazard
        {
            id = ++lastId, position = position, direction = direction.sqrMagnitude > .0001f ? direction.normalized : Vector2.down,
            halfSize = new Vector2(radius, radius * (Nebula.shape == NebulaShape.Circle ? 1f : Nebula.heightRatio)),
            speed = Nebula.speed, warningLeft = Nebula.warning, lifeLeft = Nebula.lifetime, variant = (int)(NebulaUnit() * 3f)
        });
    }

    private void StepMeteors(float delta, Rect bounds)
    {
        for (int i = meteors.Count - 1; i >= 0; i--)
        {
            var hazard = meteors[i];
            float activeTime = AdvanceWarning(ref hazard, delta);
            hazard.lifeLeft -= activeTime;
            hazard.position += hazard.direction * (hazard.speed * activeTime);
            hazard.angle = Mathf.Repeat(hazard.angle + hazard.spin * activeTime, 360f);
            if (hazard.lifeLeft <= 0f || hazard.position.y + hazard.halfSize.y < bounds.yMin
                || hazard.position.x + hazard.halfSize.x < bounds.xMin
                || hazard.position.x - hazard.halfSize.x > bounds.xMax)
                meteors.RemoveAt(i);
            else meteors[i] = hazard;
        }
        nextMeteor = Mathf.Max(0f, nextMeteor - delta);
        if (nextMeteor > 0f) return;
        nextMeteor = Meteor.interval;
        int count = Mathf.Min(Meteor.groupSize, Meteor.maxActive - meteors.Count);
        float laneOffset = MeteorUnit();
        for (int i = 0; i < count; i++)
        {
            float radius = Mathf.Lerp(Meteor.size.x, Meteor.size.y, MeteorUnit()) * .5f;
            float angle = Mathf.Lerp(Meteor.angle.x, Meteor.angle.y, MeteorUnit()) * Mathf.Deg2Rad;
            float padding = Mathf.Min(radius, bounds.width * .5f);
            float x = Mathf.Lerp(bounds.xMin + padding, bounds.xMax - padding, (i + laneOffset) / count);
            float speed = Mathf.Lerp(Meteor.speed.x, Meteor.speed.y, MeteorUnit());
            var direction = new Vector2(Mathf.Sin(angle), -Mathf.Cos(angle));
            meteors.Add(new BattleHazard
            {
                id = ++lastId, position = new Vector2(x, bounds.yMax + radius + .15f), direction = direction,
                halfSize = Vector2.one * radius, speed = speed, warningLeft = Meteor.warning,
                lifeLeft = Mathf.Clamp((bounds.height + radius * 2f + .3f) / (-direction.y * speed) + 1f, 1f, 120f),
                health = Meteor.health, variant = (int)(MeteorUnit() * 3f), angle = MeteorUnit() * 360f,
                spin = (MeteorUnit() < .5f ? -1f : 1f) * Meteor.rotationSpeed
            });
        }
    }

    public bool DamageMeteor(int id, float damage, out BattleHazard destroyed)
    {
        destroyed = default;
        if (Meteor?.destructible != true || !(damage > 0f) || !float.IsFinite(damage)) return false;
        for (int i = 0; i < meteors.Count; i++)
        {
            var hazard = meteors[i];
            if (hazard.id != id || hazard.warningLeft > 0f) continue;
            hazard.health -= damage;
            if (hazard.health > 0f) { meteors[i] = hazard; return false; }
            meteors.RemoveAt(i);
            destroyed = hazard;
            return true;
        }
        return false;
    }

    public void RemoveMeteor(int id)
    {
        for (int i = 0; i < meteors.Count; i++)
            if (meteors[i].id == id) { meteors.RemoveAt(i); return; }
    }

    private static float AdvanceWarning(ref BattleHazard hazard, float delta)
    {
        float activeDelta = Mathf.Max(0f, delta - hazard.warningLeft);
        hazard.warningLeft = Mathf.Max(0f, hazard.warningLeft - delta);
        return activeDelta;
    }

    private float NebulaUnit() => BattleAnomalyRandom.Unit(plan.seed ^ 0x11ADC0DE, ref nebulaRolls);
    private float MeteorUnit() => BattleAnomalyRandom.Unit(plan.seed ^ 0x336AC0DE, ref meteorRolls);

    public BattleAnomalySnapshot Capture() => new()
    {
        version = BattleAnomalySnapshot.CurrentVersion, plan = plan, nextNebula = nextNebula, nextMeteor = nextMeteor, nextId = lastId, stepRemainder = stepRemainder,
        nebulaRolls = nebulaRolls, meteorRolls = meteorRolls, ricochetRolls = RicochetRolls,
        nebulae = nebulae.ToArray(), meteors = meteors.ToArray(),
        portals = Portals, portalAge = portalAge, portalLife = portalLife
    };

    public void Restore(BattleAnomalySnapshot snapshot)
    {
        if (snapshot?.IsValid() != true || !plan.Matches(snapshot.plan))
            throw new ArgumentException("Anomaly snapshot does not match the battle plan.", nameof(snapshot));

        Portals = snapshot.portals;
        portalLife = snapshot.portalLife;
        portalAge = snapshot.portalAge;
        stepRemainder = snapshot.stepRemainder;
        nextNebula = snapshot.nextNebula;
        nextMeteor = snapshot.nextMeteor;
        lastId = snapshot.nextId;
        nebulaRolls = snapshot.nebulaRolls;
        meteorRolls = snapshot.meteorRolls;
        RicochetRolls = snapshot.ricochetRolls;
        nebulae.Clear();
        nebulae.AddRange(snapshot.nebulae);
        meteors.Clear();
        meteors.AddRange(snapshot.meteors);
    }
}

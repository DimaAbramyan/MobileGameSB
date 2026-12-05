using System;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

public enum BattleAnomalyKind { Ricochet, ShieldSuppression, Nebulae, MeteorShower, SpatialPortals, LightAbsorption, IndestructibleProjectiles, EnergyDepletion, EnergyOversaturation }
[Flags] public enum RicochetMovement { Straight = 1, Lateral = 2, Turning = 4 }
[Flags] public enum RicochetProjectileTypes
{
    Normal = 1, Fragile = 2, Indestructible = 4, All = Normal | Fragile | Indestructible
}
public enum NebulaShape { Circle, Ellipse, Box }
public enum NebulaMotion { FixedHeading, LimitedHoming }

[CreateAssetMenu(menuName = "Infinite/Anomaly Definition")]
public sealed class BattleAnomalyDefinition : ScriptableObject
{
    [Tooltip("Stable after publication. Never reuse the ID of a removed anomaly.")]
    public string stableId;
    public LocalizedString title = new();
    public LocalizedString description = new();
    public string englishTitle;
    [TextArea] public string englishDescription;
    public string russianTitle;
    [TextArea] public string russianDescription;
    public Sprite icon;
    public string[] incompatibleIds = Array.Empty<string>();
    public BattleAnomalySettings settings = new();

    public string GetTitle() => GetText(title, englishTitle, russianTitle);
    public string GetDescription() => GetText(description, englishDescription, russianDescription);

    private static string GetText(LocalizedString text, string english, string russian)
    {
        if (text != null && !text.IsEmpty) return text.GetLocalizedString();
        return !string.IsNullOrEmpty(russian)
            && LocalizationSettings.SelectedLocale?.Identifier.Code.StartsWith("ru", StringComparison.OrdinalIgnoreCase) == true
            ? russian : english;
    }
}

[Serializable]
public sealed class BattleAnomalySettings
{
    public BattleAnomalyKind kind;
    public RicochetSettings ricochet = new();
    [Range(1f, 4f)] public float hullMultiplier = 1.5f;
    public NebulaSettings nebulae = new();
    public MeteorSettings meteors = new();
    public SpatialPortalsSettings portals = new();
    public LightAbsorptionSettings lightAbsorption = new();
    [Min(1f)] public float playerProjectileDamageMultiplier = 1.25f;
    public EnergyOversaturationSettings energyOversaturation = new();

    internal bool IsValid => kind switch
    {
        BattleAnomalyKind.Ricochet => ricochet != null && ricochet.IsValid,
        BattleAnomalyKind.ShieldSuppression => InRange(hullMultiplier, 1f, 4f),
        BattleAnomalyKind.Nebulae => nebulae != null && nebulae.IsValid,
        BattleAnomalyKind.MeteorShower => meteors != null && meteors.IsValid,
        BattleAnomalyKind.SpatialPortals => portals != null && portals.IsValid,
        BattleAnomalyKind.LightAbsorption => lightAbsorption != null && lightAbsorption.IsValid,
        BattleAnomalyKind.IndestructibleProjectiles => float.IsFinite(playerProjectileDamageMultiplier)
            && playerProjectileDamageMultiplier >= 1f,
        BattleAnomalyKind.EnergyDepletion => true,
        BattleAnomalyKind.EnergyOversaturation => energyOversaturation?.IsValid == true,
        _ => false
    };

    internal static bool InRange(float value, float min, float max) => value >= min && value <= max;
    internal static bool Range(Vector2 value, float min, float max) =>
        InRange(value.x, min, max) && InRange(value.y, value.x, max);
}

[Serializable]
public sealed class EnergyOversaturationSettings
{
    [Min(1)] public int enemyBuffDropCountMultiplier = 2;
    [Min(1f)] public float enemyHullHealthMultiplier = 1.4f;
    [Min(1f)] public float enemyFireRateMultiplier = 1.2f;

    internal bool IsValid => enemyBuffDropCountMultiplier >= 1
        && float.IsFinite(enemyHullHealthMultiplier) && enemyHullHealthMultiplier >= 1f
        && float.IsFinite(enemyFireRateMultiplier) && enemyFireRateMultiplier >= 1f;
}

[Serializable]
public sealed class RicochetSettings
{
    [Range(1, 8)] public int maximumBounces = 1;
    public EnemyChildAttackBoundaries edges = EnemyChildAttackBoundaries.Left | EnemyChildAttackBoundaries.Right;
    [Range(0f, 1f)] public float probability = .3f;
    [Range(.25f, 2f)] public float speedAfterBounce = 1f;
    [Tooltip("Seconds added once at spawn. Authored lifetime is otherwise kept.")]
    [Range(-10f, 10f)] public float lifetimeAdjustment;
    [Range(.1f, 30f)] public float maximumLifetime = 12f;
    public RicochetMovement supportedMovement = RicochetMovement.Straight;
    public RicochetProjectileTypes projectileTypes = RicochetProjectileTypes.All;
    internal bool IsValid => maximumBounces is >= 1 and <= 8
        && edges != 0 && (edges & ~EnemyChildAttackBoundaries.All) == 0
        && supportedMovement != 0 && ((int)supportedMovement & ~7) == 0
        && projectileTypes != 0 && (projectileTypes & ~RicochetProjectileTypes.All) == 0
        && BattleAnomalySettings.InRange(probability, 0f, 1f)
        && BattleAnomalySettings.InRange(speedAfterBounce, .25f, 2f)
        && BattleAnomalySettings.InRange(lifetimeAdjustment, -10f, 10f)
        && BattleAnomalySettings.InRange(maximumLifetime, .1f, 30f);
}

[Serializable]
public sealed class NebulaSettings
{
    [Tooltip("Minimum and maximum full width, in world units.")]
    public Vector2 size = new(1.8f, 3.2f);
    [Range(0f, 3f)] public float speed = .55f;
    [Range(.25f, 60f)] public float interval = 5f;
    [Range(0f, 10f)] public float intervalJitter = 1f;
    [Range(1, 8)] public int maxActive = 3;
    [Range(.25f, 60f)] public float lifetime = 11f;
    [Tooltip("Normalized arena coordinates. An empty list uses random positions along the top.")]
    public Vector2[] spawnPositions = { new(.15f, .8f), new(.85f, .7f) };
    public NebulaShape shape = NebulaShape.Ellipse;
    [Range(.3f, 2f)] public float heightRatio = .72f;
    public NebulaMotion motion = NebulaMotion.FixedHeading;
    [Tooltip("Maximum turn speed in degrees per second. Used for Limited Homing.")]
    [Range(0f, 45f)] public float homing = 12f;
    [Range(0f, 5f)] public float warning = 1f;

    internal bool IsValid
    {
        get
        {
            if (!BattleAnomalySettings.Range(size, .2f, 12f) || maxActive is < 1 or > 8
                || !BattleAnomalySettings.InRange(speed, 0f, 3f)
                || !BattleAnomalySettings.InRange(interval, .25f, 60f)
                || !BattleAnomalySettings.InRange(intervalJitter, 0f, 10f)
                || !BattleAnomalySettings.InRange(lifetime, .25f, 60f)
                || !BattleAnomalySettings.InRange(heightRatio, .3f, 2f)
                || !BattleAnomalySettings.InRange(homing, 0f, 45f)
                || !BattleAnomalySettings.InRange(warning, 0f, 5f)
                || (uint)shape > (uint)NebulaShape.Box || (uint)motion > (uint)NebulaMotion.LimitedHoming
                || spawnPositions?.Length > 32) return false;
            if (spawnPositions != null)
                foreach (var p in spawnPositions)
                    if (!BattleAnomalySettings.InRange(p.x, 0f, 1f) || !BattleAnomalySettings.InRange(p.y, 0f, 1f))
                        return false;
            return true;
        }
    }
}

[Serializable]
public sealed class MeteorSettings
{
    public Vector2 angle = new(-10f, 10f);
    public Vector2 speed = new(2.8f, 4.5f);
    [Tooltip("Minimum and maximum collision diameter, in world units.")]
    public Vector2 size = new(.55f, 1.15f);
    [Range(.25f, 60f)] public float interval = 4f;
    [Range(1, 8)] public int groupSize = 2;
    [Range(1, 24)] public int maxActive = 8;
    [Range(0f, 100f)] public float damage = 1f;
    [Range(.1f, 1000f)] public float health = 4f;
    public bool destructible = true;
    [Range(.25f, 5f)] public float warning = .85f;
    [Range(0f, 360f)] public float rotationSpeed = 50f;
    internal bool IsValid => BattleAnomalySettings.Range(angle, -45f, 45f)
        && BattleAnomalySettings.Range(speed, .5f, 20f) && BattleAnomalySettings.Range(size, .2f, 4f)
        && BattleAnomalySettings.InRange(interval, .25f, 60f)
        && groupSize is >= 1 and <= 8 && maxActive is >= 1 and <= 24
        && BattleAnomalySettings.InRange(damage, 0f, 100f)
        && BattleAnomalySettings.InRange(health, .1f, 1000f)
        && BattleAnomalySettings.InRange(warning, .25f, 5f)
        && BattleAnomalySettings.InRange(rotationSpeed, 0f, 360f);
}

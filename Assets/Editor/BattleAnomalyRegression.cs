using System;
using System.Reflection;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class BattleAnomalyRegression
{
    [MenuItem("Tools/Battle Anomalies/Verify Configuration and Simulation")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            throw new InvalidOperationException("Run anomaly checks in idle Edit Mode.");

        var catalog = AssetDatabase.LoadAssetAtPath<BattleAnomalyCatalog>(BattleAnomalyEditorTools.CatalogPath);
        Require(catalog != null && catalog.definitions.Length >= 5 && catalog.testPresets.Length >= 10, "Sample assets");
        foreach (var preset in catalog.testPresets)
            Require(BattleAnomalyPlan.Create(2048, preset.definitions).IsValid(), preset.label);

        const int seed = 2048;
        int count = catalog.definitions.Length;
        var plan = catalog.Generate(seed, count);
        Require(plan.entries.Length == count - 1 && JsonUtility.ToJson(plan) == JsonUtility.ToJson(catalog.Generate(seed, count)),
            "Catalog RNG");
        CheckEnergyAnomalies(catalog);
        CheckHazards(plan);
        CheckHull();
        CheckCollisionMath();
        Debug.Log("Anomaly checks passed: presets, seed, energy effects, bounded simulation, snapshot replay, ship hull and shields, hit geometry.");
    }

    public static void CheckEnergyAnomalies(BattleAnomalyCatalog catalog)
    {
        var depletion = Array.Find(catalog.definitions, d => d.settings.kind == BattleAnomalyKind.EnergyDepletion);
        var oversaturation = Array.Find(catalog.definitions, d => d.settings.kind == BattleAnomalyKind.EnergyOversaturation);
        var ricochet = Array.Find(catalog.definitions, d => d.settings.kind == BattleAnomalyKind.Ricochet);
        Require(depletion != null && oversaturation != null, "Energy definitions registered");
        try
        {
            BattleAnomalyPlan.Create(32, new[] { depletion, oversaturation });
            throw new InvalidOperationException("Both energy anomalies were accepted");
        }
        catch (ArgumentException) { }

        var plan = BattleAnomalyPlan.Create(32, new[] { oversaturation, ricochet });
        var snapshot = JsonUtility.FromJson<BattleAnomalySnapshot>(
            JsonUtility.ToJson(new BattleAnomalySimulation(plan).Capture()));
        Require(snapshot.IsValid() && snapshot.plan.Find(BattleAnomalyKind.Ricochet) != null, "Energy checkpoint with another anomaly");
        Require(snapshot.plan.Find(BattleAnomalyKind.EnergyOversaturation).energyOversaturation.enemyBuffDropCountMultiplier == 2,
            "Energy checkpoint retained loot multiplier");
        var depletionPlan = BattleAnomalyPlan.Create(32, new[] { depletion, ricochet });
        var invalid = new BattleAnomalyPlan { entries = new[] { depletionPlan.entries[0], plan.entries[0] } };
        Array.Sort(invalid.entries, (a, b) => StringComparer.Ordinal.Compare(a.id, b.id));
        Require(!invalid.IsValid(), "Saved plan rejects both energy anomalies");

        var host = new GameObject("Energy anomaly regression") { hideFlags = HideFlags.HideAndDontSave };
        host.SetActive(false);
        try
        {
            var manager = new EnemyManager();
            var configure = typeof(EnemyManager).GetMethod("ConfigureBattleAnomalies", BindingFlags.Instance | BindingFlags.NonPublic);
            var apply = typeof(EnemyManager).GetMethod("ApplyAnomalyHull", BindingFlags.Instance | BindingFlags.NonPublic);
            var enemy = host.AddComponent<Enemy>();
            var player = host.AddComponent<ParentShip>();
            SetPrivate(enemy, typeof(Enemy), "_maxHealth", 10f);
            SetPrivate(enemy, typeof(Enemy), "enemyManager", manager);
            configure.Invoke(manager, new object[] { snapshot.plan });
            apply.Invoke(manager, new object[] { enemy });
            apply.Invoke(manager, new object[] { enemy });
            Require(Mathf.Approximately(enemy.MaximumHealth, 14f)
                && Mathf.Approximately(enemy.AttackSpeedMultiplier, 1.2f), "Enemy multipliers applied once");

            var burst = new EnemyBurstAttackSettings();
            burst.ConfigureLegacyRepeatedBurst(2, 0f, 1f);
            var clock = new EnemyAttackClock();
            var schedule = new EnemyAttackPatternSchedule();
            float attackTime = clock.Tick(0f, enemy.AttackSpeedMultiplier);
            schedule.Begin(burst, attackTime, enemy.FireRateMultiplier, false);
            schedule.Advance(burst, attackTime, enemy.FireRateMultiplier);
            Require(!schedule.IsDue(clock.Tick(.8f, enemy.AttackSpeedMultiplier))
                && schedule.IsDue(clock.Tick(.85f, enemy.AttackSpeedMultiplier)), "Burst cadence uses the scaled attack clock");

            var drop = host.AddComponent<WaveBuffDropController>();
            var subWave = host.AddComponent<TrajectoryEnemySubWave>();
            var subDrop = host.AddComponent<SubWaveBuffDropController>();
            SetPrivate(subWave, typeof(TrajectoryEnemySubWave), "enemyCount", 8);
            SetPrivate(subWave, typeof(TrajectoryEnemySubWave), "enemyPrefab", enemy);
            SetPrivate(enemy, typeof(Enemy), "DoHaveBuff", true);
            SetPrivate(drop, typeof(WaveBuffDropController), "enemyManager", manager);
            SetPrivate(drop, typeof(WaveBuffDropController), "minBuffs", 1);
            SetPrivate(drop, typeof(WaveBuffDropController), "maxBuffs", 1);
            var profile = AssetDatabase.LoadAssetAtPath<WaveBuffDropWeightProfile>("Assets/Config/Levels/WaveBuffDropWeightProfile.asset");
            Require(profile != null, "Drop profile fixture");
            SetPrivate(drop, typeof(WaveBuffDropController), "weightProfile", profile);
            var reserved = typeof(SubWaveBuffDropController).GetField("reservedBuffCount", BindingFlags.Instance | BindingFlags.NonPublic);
            drop.PrepareDropAssignments(new[] { subWave });
            Require((int)reserved.GetValue(subDrop) == 2, "Doubled reservation and subwave cap");

            configure.Invoke(manager, new object[] { depletionPlan });
            Require(Mathf.Approximately(enemy.MaximumHealth, 10f)
                && Mathf.Approximately(enemy.AttackSpeedMultiplier, 1f), "Energy ends and reverses stat changes");
            drop.PrepareDropAssignments(new[] { subWave });
            Require((int)reserved.GetValue(subDrop) == 1, "Depletion preserves other reservation counts");

            var weapon = host.AddComponent<BuffLevel>();
            var other = host.AddComponent<Buff>();
            var weaponWeight = new WaveBuffDropWeight();
            var otherWeight = new WaveBuffDropWeight();
            SetPrivate(weaponWeight, typeof(WaveBuffDropWeight), "rewardPrefab", weapon);
            SetPrivate(otherWeight, typeof(WaveBuffDropWeight), "rewardPrefab", other);
            var baseWeights = new WaveBuffDropRuntimeWeights(new[] { weaponWeight }, player, 0f);
            Require(baseWeights.TryPick(out var picked) && picked == weapon, "Weapon pickup eligible before depletion");
            var filtered = new WaveBuffDropRuntimeWeights(new[] { weaponWeight, otherWeight }, player, 0f, true);
            Require(filtered.TryPick(out picked) && picked == other, "Depletion excludes only weapon pickup");
        }
        finally { UnityEngine.Object.DestroyImmediate(host); }
    }

    private static void SetPrivate(object target, Type type, string field, object value) =>
        type.GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);

    private static void CheckHazards(BattleAnomalyPlan plan)
    {
        var bounds = new Rect(-3f, -5f, 6f, 10f);
        var target = new Vector2(0f, -3f);
        var original = new BattleAnomalySimulation(plan);
        var restored = new BattleAnomalySimulation(plan);
        for (int i = 0; i < 150; i++)
            original.Step(.02f, bounds, target);

        var boundary = JsonUtility.FromJson<BattleAnomalySnapshot>(JsonUtility.ToJson(original.Capture()));
        Require(boundary.IsValid() && boundary.nebulae.Length > 0 && boundary.meteors.Length > 0, "Checkpoint payload");
        restored.Restore(boundary);
        var cloud = restored.Nebulae[0];
        Require(restored.BlocksSwitch(cloud.position) && !restored.BlocksSwitch(new Vector2(100f, 100f)), "Nebula boundaries");
        var meteor = restored.Meteors[0];
        Require(meteor.direction.y < 0f && Mathf.Abs(meteor.direction.x) <= Mathf.Sin(10f * Mathf.Deg2Rad), "Meteor heading");
        Require(!restored.DamageMeteor(meteor.id, meteor.health * .5f, out _)
            && restored.DamageMeteor(meteor.id, meteor.health, out _), "Meteor health");
        restored.Restore(boundary);

        for (int i = 0; i < 600; i++)
        {
            original.Step(.02f, bounds, target);
            restored.Step(.02f, bounds, target);
            Require(restored.Nebulae.Count <= restored.Nebula.maxActive && restored.Meteors.Count <= restored.Meteor.maxActive,
                "Hazard caps");
        }
        Require(JsonUtility.ToJson(original.Capture()) == JsonUtility.ToJson(restored.Capture()), "Checkpoint replay");
        boundary.version++;
        Require(!boundary.IsValid(), "Reject unknown snapshot version");
    }

    private static void CheckHull()
    {
        var temporaryScene = EditorSceneManager.NewPreviewScene();
        try
        {
            var gameObject = new GameObject("Hull validation");
            SceneManager.MoveGameObjectToScene(gameObject, temporaryScene);
            var ship = gameObject.AddComponent<ParentShip>();
            ship.AddMaxShieldPoints(5f);
            var suppress = typeof(ParentShip).GetMethod("SetShieldSuppression", BindingFlags.Instance | BindingFlags.NonPublic);
            float previous = 0f;
            foreach (var (health, expected) in new[] { (10f, 15f), (15f, 23f), (21f, 32f) })
            {
                ship.AddMaxHealthPoints(health - previous);
                ship.SetHealthPoints(health * .5f);
                ship.SetShieldPoints(5f);
                suppress.Invoke(ship, new object[] { 1.5f });
                Require(ship.MaximumHealthPoints == expected && ship.CurrentHealthPoints == expected * .5f, "Effective hull");
                ship.HealShield(5f);
                Require(ship.MaximumShieldPoints == 0f && ship.CurrentShieldPoints == 0f, "Shield suppression");
                ship.SetHealthPoints(expected * .25f);
                suppress.Invoke(ship, new object[] { 0f });
                Require(ship.MaximumHealthPoints == health && ship.CurrentHealthPoints == health * .25f
                    && ship.MaximumShieldPoints == 5f && ship.CurrentShieldPoints == 0f, "Reversible hull and shield capacity");
                previous = health;
            }
        }
        finally { EditorSceneManager.ClosePreviewScene(temporaryScene); }
    }

    private static void CheckCollisionMath()
    {
        float2 min = new(-1f), max = new(1f);
        var reflected = EnemyProjectileScreenBounce.ResolveLimited(new float2(.5f, 0f), new float2(1.5f, 0f),
            min, max, EnemyChildAttackBoundaries.Left | EnemyChildAttackBoundaries.Right,
            1, out var sign, out _, out int bounces, .5f);
        Require(bounces == 1 && sign.x == -1f && reflected.x == .75f, "Ricochet sweep and speed");
        EnemyProjectileScreenBounce.ResolveLimited(reflected, new float2(-4f, 0f), min, max,
            EnemyChildAttackBoundaries.All, 0, out _, out _, out bounces);
        Require(bounces == 0, "Ricochet cap");

        var target = new PlayerProjectileCollisionTarget { Min = min, Max = max, CircleRadius = 1f };
        float2 corner = new(.9f);
        Require(!PlayerProjectileCollisionMath.IntersectsTarget(corner, corner, target, 0f)
            && PlayerProjectileCollisionMath.IntersectsTarget(new float2(-2f, 0f), new float2(2f, 0f), target, 0f),
            "Meteor circle is narrower than its bounding box");
    }

    private static void Require(bool condition, string check)
    {
        if (!condition) throw new InvalidOperationException("Anomaly validation failed: " + check);
    }
}

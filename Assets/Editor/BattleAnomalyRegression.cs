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
        Require(plan.entries.Length == count && JsonUtility.ToJson(plan) == JsonUtility.ToJson(catalog.Generate(seed, count)),
            "Catalog RNG");
        CheckHazards(plan);
        CheckHull();
        CheckCollisionMath();
        Debug.Log("Anomaly checks passed: presets, seed, bounded simulation, snapshot replay, ship hull and shields, hit geometry.");
    }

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

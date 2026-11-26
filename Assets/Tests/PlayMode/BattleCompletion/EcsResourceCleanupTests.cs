using System;
using System.Reflection;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

public sealed class EcsResourceCleanupTests
{
    const BindingFlags F = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static Type T(string name) => Type.GetType(name + ", Assembly-CSharp", true);
    static void Set(object obj, string field, object value) => obj.GetType().GetField(field, F).SetValue(obj, value);
    static object Call(object obj, string method, params object[] args) => obj.GetType().GetMethod(method, F).Invoke(obj, args);
    static Entity EntityWith(EntityManager manager, string component)
        => manager.CreateEntity(ComponentType.ReadWrite(T(component)));

    [Test] public void RepeatedBattleServicesReleaseProjectilesTemplatesAndRegistriesInSharedWorld()
    {
        using var world = new World("Repeated battle resource cleanup");
        var manager = world.EntityManager;
        var detection = NativeLeakDetection.Mode;
        NativeLeakDetection.Mode = NativeLeakDetectionMode.EnabledWithStackTrace;
        try
        {
            for (int cycle = 0; cycle < 8; cycle++)
            {
                var enemyObject = new GameObject("Enemy registry fixture"); enemyObject.SetActive(false);
                var playerObject = new GameObject("Player registry fixture"); playerObject.SetActive(false);
                var enemyRegistry = enemyObject.AddComponent(T("EnemyProjectileCollisionRegistry"));
                var playerRegistry = playerObject.AddComponent(T("PlayerProjectileCollisionRegistry"));
                var enemySpawner = Activator.CreateInstance(T("EnemyProjectileEcsSpawner"));
                var playerSpawner = Activator.CreateInstance(T("PlayerProjectileEcsSpawner"));
                foreach (var service in new object[] { enemyRegistry, playerRegistry, enemySpawner, playerSpawner })
                { Set(service, "entityWorld", world); Set(service, "entityManager", manager); }
                Set(enemyRegistry, "registryEntity", manager.CreateEntity());
                Set(playerRegistry, "registryEntity", manager.CreateEntity());
                EntityWith(manager, "EnemyProjectileStaticData");
                EntityWith(manager, "PlayerProjectileStaticData");
                EntityWith(manager, "PlayerProjectileExplosionData");
                try
                {
                    // Alternate DI teardown orders. Registries and spawners may both clean entities.
                    if (cycle % 2 == 0) { Call(enemySpawner, "Dispose"); Call(playerSpawner, "Dispose"); }
                    // Inactive test fixtures never receive Unity's OnDestroy callback automatically.
                    Call(enemyRegistry, "OnDestroy"); Call(playerRegistry, "OnDestroy");
                    UnityEngine.Object.DestroyImmediate(enemyObject); UnityEngine.Object.DestroyImmediate(playerObject);
                    Call(enemySpawner, "Dispose"); Call(playerSpawner, "Dispose");
                    Assert.That(manager.UniversalQuery.CalculateEntityCount(), Is.Zero, "Cycle " + cycle);
                    Assert.That(Call(enemySpawner, "EnsureEntityManager"), Is.False);
                    Assert.That(Call(playerSpawner, "EnsureEntityManager"), Is.False);
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(enemyObject); UnityEngine.Object.DestroyImmediate(playerObject);
                    Call(enemySpawner, "Dispose"); Call(playerSpawner, "Dispose");
                }
            }
        }
        finally { NativeLeakDetection.Mode = detection; }
    }

    [Test] public void DestroyedWorldRejectsDelayedOperationsAndRepeatedDisposal()
    {
        var world = new World("World-first shutdown");
        var enemyObject = new GameObject("Enemy registry fixture"); enemyObject.SetActive(false);
        var registry = enemyObject.AddComponent(T("EnemyProjectileCollisionRegistry"));
        var enemySpawner = T("EnemyProjectileEcsSpawner").GetMethod("CreatePerformanceWorld", F)
            .Invoke(null, new object[] { world, registry });
        var playerSpawner = Activator.CreateInstance(T("PlayerProjectileEcsSpawner"));
        Set(playerSpawner, "entityWorld", world); Set(playerSpawner, "entityManager", world.EntityManager);
        try
        {
            world.Dispose();
            Assert.That(Call(enemySpawner, "EnsureEntityManager"), Is.False);
            Assert.That(Call(playerSpawner, "EnsureEntityManager"), Is.False);
            Call(enemySpawner, "UpdateLasers", 1f, null);
            Call(enemySpawner, "Dispose"); Call(playerSpawner, "Dispose");
            Call(enemySpawner, "Dispose"); Call(playerSpawner, "Dispose");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(enemyObject);
            Call(enemySpawner, "Dispose"); Call(playerSpawner, "Dispose");
            if (world.IsCreated) world.Dispose();
        }
    }
}

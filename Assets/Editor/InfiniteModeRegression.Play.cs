using System;
using System.Collections;
using Unity.Entities;
using UnityEditor;
using UnityEngine;

public static partial class InfiniteModeRegression
{
    public static IEnumerator PlayTwoLevelsAndDefeat() => ExerciseLiveManager(false);
    public static IEnumerator PlayAbandonAndRestart() => ExerciseLiveManager(true);
    static IEnumerator ExerciseLiveManager(bool abandon)
    {
        if (!Application.isPlaying) throw new InvalidOperationException("Play Mode required");
        var random = UnityEngine.Random.state;
        float oldScale = Time.timeScale;
        using var f = new Fixture();
        using var world = new World("Infinite lifecycle regression", WorldFlags.Game);
        EnemyProjectileEcsSpawner spawner = null;
        PlayerProjectileEcsSpawner playerSpawner = null;
        try
        {
            Time.timeScale = 1;
            foreach (var template in f.config.catalog.templates)
            {
                var source = f.Go("Isolated runtime encounter " + template.id);
                source.AddComponent<InfiniteRegressionEncounter>(); source.SetActive(true); template.prefab = source;
            }
            f.Start();
            var playerHost = f.Go("Infinite regression player"); playerHost.AddComponent<Rigidbody2D>().gravityScale = 0;
            var selection = playerHost.AddComponent<ShipSelect>(); var player = playerHost.AddComponent<PlayerController>();
            var ships = new ParentShip[2];
            for (int i = 0; i < ships.Length; i++)
            {
                var shipObject = f.Go("Infinite regression ship " + i); shipObject.transform.SetParent(playerHost.transform);
                var ship = shipObject.AddComponent<ParentShip>(); ships[i] = ship;
                var data = f.Asset<ShipData>(); Set(data, "mass", 1f); Set(data, "maximumHealthPoints", 100f); Set(data, "maximumShieldPoints", 20f);
                Set(ship, "ShipData", data); typeof(ParentShip).GetProperty("RunSlot").SetValue(ship, i);
                shipObject.AddComponent<WeaponController>(); shipObject.SetActive(true);
            }
            playerHost.SetActive(true); player.enabled = false;
            typeof(ShipSelect).GetMethod("InitializeShips", Fields).Invoke(selection, null);
            ships[0].SetHealthPoints(6); ships[0].SetShieldPoints(2);
            var loadout = f.Snapshot().loadouts[0]; f.team.AllSavesThatLoaded = new[] { loadout, loadout };
            var registry = f.Go("Infinite regression collision registry").AddComponent<EnemyProjectileCollisionRegistry>();
            registry.BindPerformanceWorld(world, player);
            spawner = EnemyProjectileEcsSpawner.CreatePerformanceWorld(world, registry);
            playerSpawner = new PlayerProjectileEcsSpawner();
            Set(playerSpawner, "entityWorld", world); Set(playerSpawner, "entityManager", world.EntityManager);
            var playerTemplate = world.EntityManager.CreateEntity(typeof(PlayerProjectileStaticData), typeof(Prefab));
            var bullet = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefub/Enemy Projectiles/Bullet.prefab").GetComponent<EnemyBullet>();
            var host = f.Go("Infinite regression wave manager");
            var manager = host.AddComponent<WaveManager>(); manager.enabled = false;
            Set(manager, "container", new Zenject.DiContainer()); Set(manager, "levelCatalog", f.levels);
            Set(manager, "infinite", f.run); Set(manager, "checkpoints", f.checkpoint);
            Set(manager, "playerController", player); Set(manager, "enemyManager", new EnemyManager());
            Set(manager, "projectileCollisionRegistry", registry); Set(manager, "projectileSpawner", spawner);
            Set(manager, "playerProjectileSpawner", playerSpawner);
            Set(manager, "resourceWallet", f.wallet); Set(manager, "levelProgressService", new LevelProgressService(f.saves));
            Set(manager, "enableDebugLogs", false);
            // Manual lifecycle fixture disables Update; do not start an Update-driven slow-motion timer.
            Set(manager, "waveClearSlowMotionDuration", 0f);
            var victory = f.Go("Infinite regression forbidden Classic victory"); Set(manager, "EndGame", victory);
            var defeat = f.Go("Infinite regression GameOver"); Set(manager, "GameOver", defeat);
            var popupHost = f.Go("Infinite regression immediate popup");
            var popup = popupHost.AddComponent<WaveProgressPopup>();
            var popupRoot = f.Go("Infinite regression popup root"); popupRoot.transform.SetParent(popupHost.transform);
            Set(popup, "root", popupRoot); Set(popup, "visibleDuration", 0f); popupHost.SetActive(true);
            Set(manager, "waveProgressPopup", popup);
            host.SetActive(true);
            f.checkpoint.BeginBattle();
            typeof(WaveManager).GetMethod("Activate", Fields).Invoke(manager, null);
            int boundaries = 0; bool clean = true, healthKept = true;
            f.run.BetweenLevelsEntered += () =>
            {
                boundaries++;
                using var enemies = world.EntityManager.CreateEntityQuery(typeof(EnemyProjectileStaticData));
                using var projectiles = world.EntityManager.CreateEntityQuery(typeof(PlayerProjectileStaticData));
                using var explosions = world.EntityManager.CreateEntityQuery(typeof(PlayerProjectileExplosionData));
                clean &= enemies.CalculateEntityCount() == 0 && projectiles.CalculateEntityCount() == 0 && explosions.CalculateEntityCount() == 0;
                clean &= world.EntityManager.Exists(playerTemplate);
                healthKept &= ships[0].CurrentHealthPoints == 6 && ships[0].CurrentShieldPoints == 2;
            };
            string classic = JsonUtility.ToJson(f.saves.ReadSnapshot().progression);
            for (int level = 1; level <= 2; level++)
            {
                int waves = f.run.Current.level.waves.Count;
                for (int wave = 0; wave < waves; wave++)
                {
                    for (int frame = 0; frame < 120 && !Field<bool>(manager, "infiniteWaveActive"); frame++) yield return null;
                    Check(Field<bool>(manager, "infiniteWaveActive"), "Infinite wave failed to activate: " + InfiniteDiagnostic(manager));
                    Check(f.run.Current.currentLevelIndex == level && f.run.Current.currentWaveIndex == wave, "Wave cursor is incorrect");
                    if (wave == waves - 1)
                    {
                        Check(spawner.TrySpawn(bullet, Vector3.zero, Vector3.up, 1), "Reusable ECS spawner failed");
                        world.EntityManager.CreateEntity(typeof(PlayerProjectileStaticData));
                        world.EntityManager.CreateEntity(typeof(PlayerProjectileExplosionData));
                    }
                    manager.CompleteCurrentWave(); manager.CompleteCurrentWave();
                    yield return null;
                }
                for (int frame = 0; frame < 120 && f.run.Current.currentLevelIndex == level; frame++) yield return null;
                Check(f.run.Current.currentLevelIndex == level + 1, "Completed level did not advance exactly once");
            }
            Check(boundaries == 2 && clean && healthKept, "Level cleanup, template retention or HP/Shield preservation failed");
            Check(!victory.activeSelf && manager.CompletionResult == null, "Infinite triggered Classic victory");
            Check(JsonUtility.ToJson(f.saves.ReadSnapshot().progression) == classic, "Infinite granted campaign rewards/progress");
            Check(f.checkpoint.Read()?.infinite.currentLevelIndex == 3, "Next level was not checkpointed");
            if (abandon)
            {
                Check(manager.AbandonInfiniteBattle(), "Voluntary exit failed");
                Check(f.run.Current.phase == InfiniteRunPhase.RunAbandoned && !f.checkpoint.HasUnfinishedRun, "Abandoned run remains active");
                Check(f.run.TryStartNew(7919, out _) && f.run.Current.currentLevelIndex == 1 && f.run.Current.currentWaveIndex == 0, "Restart did not reset run metadata");
                Check(f.team.AllSavesThatLoaded.Length == 2, "Restart discarded selected team");
            }
            else
            {
                manager.MainHeroIsDead();
                Check(f.run.Current.phase == InfiniteRunPhase.RunDefeated && defeat.activeSelf && !f.checkpoint.HasUnfinishedRun, "Existing GameOver did not end Infinite");
            }
        }
        finally
        {
            spawner?.Dispose(); playerSpawner?.Dispose(); Time.timeScale = oldScale; UnityEngine.Random.state = random;
        }
    }

    static string InfiniteDiagnostic(WaveManager manager)
    {
        if (manager == null) return "no WaveManager";
        var state = manager.InfiniteState;
        return $"phase={state?.phase}, level={state?.currentLevelIndex}, wave={state?.currentWaveIndex}, "
            + $"cursor={Field<int>(manager, "currentWaveIndex")}, active={Field<bool>(manager, "infiniteWaveActive")}, "
            + $"scheduled={Field<bool>(manager, "infiniteTransitionScheduled")}, scale={Time.timeScale}, "
            + $"slow={Field<float>(manager, "slowMotionRemaining")}, enabled={manager.isActiveAndEnabled}, finished={manager.IsBattleFinished}, "
            + $"routine={Field<Coroutine>(manager, "waveRoutine") != null}, checkpoints={Field<WaveCheckpointService>(manager, "checkpoints")?.PersistenceStatus}";
    }

    public static void LaunchUsesSelectedLoadouts()
    {
        using var f = new Fixture();
        string preferences = PlayerPrefs.GetString("MainMenuSelectedShips", string.Empty);
        var selection = new TeamSelectionService(f.saves);
        var selected = new[]
        {
            new SaveShip(1, new[] { new WeaponDataSer(0, new Vector3(.25f,.5f), 1, null, true, "fixture-slot") }, "Infinite A", "") { hullContentId = "isolated-hull" },
            new SaveShip(1, Array.Empty<WeaponDataSer>(), "Infinite B", "") { hullContentId = "isolated-hull" }
        };
        selected[0].colors.primary = Color.cyan;
        selected[0].surface.materialId = "holographic";
        var memory = Field<object>(selection, "state");
        Set(memory, "ships", selected); Set(memory, "shipNames", new[] { "Infinite A", "Infinite B" });
        var launch = new BattleLaunchService(selection, f.team); Set(launch, "checkpoints", f.checkpoint);
        var launcher = f.Go("Isolated existing-launcher contract").AddComponent<InfiniteModeLauncher>();
        Set(launcher, "infinite", f.run); Set(launcher, "battleLaunch", launch); Set(launcher, "checkpoints", f.checkpoint);
        Check(launcher.TryPrepareRun(7919, out string reason), reason);
        Check(LevelLoader.SelectedMode == BattleMode.Infinite && f.run.Current.runSeed == 7919, "Launcher did not select Infinite context");
        Check(f.team.AllSavesThatLoaded.Length == 2 && f.team.AllSavesThatLoaded[0].shipName == "Infinite A", "Launcher lost selected ships");
        var first = f.team.AllSavesThatLoaded[0];
        Check(first.WeaponData.Length == 1 && first.WeaponData[0].place == new Vector3(.25f,.5f)
            && first.WeaponData[0].slotId == "fixture-slot" && first.colors.primary == Color.cyan
            && first.surface.materialId == "holographic", "Launcher changed selected weapon/customization settings");
        Check(!ReferenceEquals(first.colors, selected[0].colors) && !ReferenceEquals(first.WeaponData, selected[0].weaponData), "Launcher kept mutable blueprint references");
        Check(PlayerPrefs.GetString("MainMenuSelectedShips", string.Empty) == preferences, "Test changed real selected-ship preferences");
    }
}

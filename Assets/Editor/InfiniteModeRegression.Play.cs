using System;
using System.Collections;
using Unity.Entities;
using UnityEditor;
using UnityEngine;

public static partial class InfiniteModeRegression
{
    public static IEnumerator PlayTwoLevelsAndDefeat() => ExerciseLiveManager(false);
    public static IEnumerator PlayAbandonAndRestart() => ExerciseLiveManager(true);
    public static IEnumerator PlayMixedSectorRoute() => ExerciseLiveManager(false, withRoute: true);
    static IEnumerator ExerciseLiveManager(bool abandon, bool withRoute = false)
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
            if (withRoute)
            {
                var sector = f.Asset<InfiniteMapConfig>();
                sector.routeCount = 1;
                sector.combatLayerCount = 1;
                sector.nodeTypes = new[] { new InfiniteMapNodeRule { type = InfiniteMapNodeType.Event } };
                f.config.sectorConfigurations = new[] { sector };
                f.config.eventCatalog = EventCatalogFor(f, "abandoned-freighter");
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
            foreach (var ship in ships)
                Near(ship.CurrentHealthPoints, ship.MaximumHealthPoints, "New run did not start with full HP");
            ships[0].SetHealthPoints(6); ships[0].SetShieldPoints(2);
            ships[1].SetHealthPoints(4); ships[1].SetShieldPoints(3);
            for (int i = 0; i < ships.Length; i++)
            {
                ships[i].AddBarrier(ShipBarrierType.Temporary, 2f + i);
                ships[i].AddBarrier(ShipBarrierType.Permanent, 5f + i);
            }
            selection.SwitchShip();
            Check(player.CurrentShip == ships[1] && ships[0].CurrentHealthPoints == 6
                && ships[1].CurrentHealthPoints == 4, "Switching restored hull HP");
            selection.SwitchShip();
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
            int boundaries = 0; bool clean = true, healthKept = true, barriersKept = true;
            f.run.BetweenLevelsEntered += () =>
            {
                boundaries++;
                using var enemies = world.EntityManager.CreateEntityQuery(typeof(EnemyProjectileStaticData));
                using var projectiles = world.EntityManager.CreateEntityQuery(typeof(PlayerProjectileStaticData));
                using var explosions = world.EntityManager.CreateEntityQuery(typeof(PlayerProjectileExplosionData));
                clean &= enemies.CalculateEntityCount() == 0 && projectiles.CalculateEntityCount() == 0 && explosions.CalculateEntityCount() == 0;
                clean &= world.EntityManager.Exists(playerTemplate);
                healthKept &= ships[0].CurrentHealthPoints == 6 && ships[0].CurrentShieldPoints == 2
                    && ships[1].CurrentHealthPoints == 4 && ships[1].CurrentShieldPoints == 3;
                for (int i = 0; i < ships.Length; i++)
                    barriersKept &= ships[i].GetBarrier(ShipBarrierType.Temporary) == 0f
                        && ships[i].GetBarrier(ShipBarrierType.Permanent) == 5f + i;
            };
            string classic = JsonUtility.ToJson(f.saves.ReadSnapshot().progression);
            bool visitedEvent = false, previewedBattle = false;
            for (int level = 1; level <= 2; level++)
            {
                int waves = f.run.Current.level.waves.Count;
                for (int wave = 0; wave < waves; wave++)
                {
                    for (int frame = 0; frame < 120 && !Field<bool>(manager, "infiniteWaveActive"); frame++) yield return null;
                    Check(Field<bool>(manager, "infiniteWaveActive"), "Infinite wave failed to activate: " + InfiniteDiagnostic(manager));
                    Check(f.run.Current.currentLevelIndex == level && f.run.Current.currentWaveIndex == wave, "Wave cursor is incorrect");
                    for (int i = 0; i < ships.Length; i++)
                        Near(ships[i].GetBarrier(ShipBarrierType.Temporary), level == 1 ? 2f + i : 0f,
                            "Temporary barrier was lost within a battle or leaked into the next battle");
                    if (wave == waves - 1)
                    {
                        Check(spawner.TrySpawn(bullet, Vector3.zero, Vector3.up, 1), "Reusable ECS spawner failed");
                        world.EntityManager.CreateEntity(typeof(PlayerProjectileStaticData));
                        world.EntityManager.CreateEntity(typeof(PlayerProjectileExplosionData));
                    }
                    manager.CompleteCurrentWave(); manager.CompleteCurrentWave();
                    yield return null;
                }
                for (int frame = 0; frame < 120 && f.run.Current.currentLevelIndex == level; frame++)
                {
                    var route = withRoute ? manager.transform.Find("Infinite sector route") : null;
                    if (route != null && route.gameObject.activeSelf)
                    {
                        var buttons = route.GetComponentsInChildren<UnityEngine.UI.Button>();
                        Check(Array.Exists(buttons, item => item.name == "Event")
                            && Array.Exists(buttons, item => item.name == "Battle"), "Route view did not distinguish the node types");
                        Check(route.GetComponentInChildren<UnityEngine.UI.ScrollRect>() != null, "Route has no responsive scroll viewport");
                        if (!previewedBattle && level == 1)
                        {
                            Check(buttons.Length == f.run.Current.sector.nodes.Length && buttons[^1].interactable,
                                "The off-route battle button is inaccessible");
                            string savedRoute = f.saves.ReadRunState().payloadJson;
                            var originalRoute = f.run.Current;
                            buttons[^1].onClick.Invoke();
                            for (int wait = 0; wait < 120 && !Field<bool>(manager, "infiniteWaveActive"); wait++)
                                yield return null;
                            Check(Field<bool>(manager, "infiniteWaveActive") && !ReferenceEquals(f.run.Current, originalRoute),
                                "The off-route button did not start a preview battle");
                            ships[0].SetHealthPoints(1f);
                            manager.MainHeroIsDead();
                            for (int wait = 0; wait < 120 && !ReferenceEquals(f.run.Current, originalRoute); wait++)
                                yield return null;
                            Check(ReferenceEquals(f.run.Current, originalRoute) && !manager.IsBattleFinished
                                && f.saves.ReadRunState().payloadJson == savedRoute && ships[0].CurrentHealthPoints == 6f,
                                "Preview battle changed the saved route or ship state");
                            previewedBattle = true;
                            yield return null;
                            continue;
                        }
                        int next = Array.FindIndex(f.run.Current.sector.nodes, node => node.state == InfiniteMapNodeState.Available);
                        var choice = (uint)next < (uint)buttons.Length ? buttons[next] : null;
                        if (choice != null && choice.name == "Event")
                        {
                            Check(buttons[0].targetGraphic.color != choice.targetGraphic.color,
                                "Event and Battle share the same color");
                            choice.onClick.Invoke();
                            InfiniteEventView view = null;
                            for (int wait = 0; wait < 60 && view == null; wait++)
                            {
                                yield return null;
                                view = route.GetComponentInChildren<InfiniteEventView>();
                            }
                            Check(view != null && f.run.Current.activeEvent?.stageId == "signal",
                                "Selecting Event did not open the existing prefab on its initial stage");
                            Check(f.run.Current.currentLevelIndex == level && f.run.Current.phase == InfiniteRunPhase.BetweenLevels
                                && !Field<bool>(manager, "infiniteWaveActive"), "Clicking Event started a battle");
                            var image = Field<UnityEngine.UI.Image>(view, "illustration");
                            var before = image.sprite;
                            var firstButtons = view.GetComponentsInChildren<UnityEngine.UI.Button>();
                            Check(firstButtons.Length == 3, "The initial stage has the wrong number of choices");
                            firstButtons[1].onClick.Invoke();
                            firstButtons[0].onClick.Invoke();
                            for (int wait = 0; wait < 60 && image.sprite == before; wait++) yield return null;
                            Check(view != null && image.sprite != before && f.run.Current.activeEvent?.stageId == "hold",
                                "The selected stage did not update the existing window");
                            var nextButtons = view.GetComponentsInChildren<UnityEngine.UI.Button>();
                            Check(nextButtons.Length == 3 && f.wallet.Metal == 0, "Choices were not rebuilt or a double click granted metal");
                            nextButtons[2].onClick.Invoke();
                            for (int wait = 0; wait < 60 && f.run.Current.activeEvent != null; wait++) yield return null;
                            Check(f.checkpoint.Read()?.infinite.sector.nodes[1].state == InfiniteMapNodeState.Completed,
                                "The Event visit was not checkpointed");
                            visitedEvent = true;
                        }
                        else if (choice != null) choice.onClick.Invoke();
                    }
                    yield return null;
                }
                Check(f.run.Current.currentLevelIndex == level + 1, "Completed level did not advance exactly once");
            }
            if (withRoute) Check(previewedBattle && visitedEvent && f.run.Current.sector.sectorIndex == 2,
                "Route did not visit Event and roll over to the next sector");
            Check(boundaries == 2 && clean && healthKept, "Level cleanup, template retention or HP/Shield preservation failed");
            Check(barriersKept, "Battle boundary did not clear only temporary barriers");
            Check(!victory.activeSelf && manager.CompletionResult == null, "Infinite triggered Classic victory");
            Check(JsonUtility.ToJson(f.saves.ReadSnapshot().progression) == classic, "Infinite granted campaign rewards/progress");
            var saved = f.checkpoint.Read();
            Check(saved?.infinite.currentLevelIndex == 3, "Next level was not checkpointed");
            Near(saved.player.ships[0].health, 6f, "Next level saved incorrect lead hull HP");
            Near(saved.player.ships[1].health, 4f, "Next level saved incorrect reserve hull HP");
            ships[0].SetHealthPoints(1f);
            ships[1].SetHealthPoints(9f);
            Check(f.checkpoint.TryPrepareContinue() && player.RestoreRunState(f.checkpoint.PendingResume.player),
                "Next-level Wave Checkpoint did not restore");
            Near(ships[0].CurrentHealthPoints, 6f, "Checkpoint did not restore lead hull HP");
            Near(ships[1].CurrentHealthPoints, 4f, "Checkpoint did not restore reserve hull HP");
            f.checkpoint.BeginBattle();
            if (abandon)
            {
                Check(manager.AbandonInfiniteBattle(), "Voluntary exit failed");
                Check(f.run.Current.phase == InfiniteRunPhase.RunAbandoned && !f.checkpoint.HasUnfinishedRun, "Abandoned run remains active");
                Check(f.run.TryStartNew(7919, out _) && f.run.Current.currentLevelIndex == 1 && f.run.Current.currentWaveIndex == 0, "Restart did not reset run metadata");
                Check(f.team.AllSavesThatLoaded.Length == 2, "Restart discarded selected team");
            }
            else
            {
                ships[1].Dying();
                for (int frame = 0; frame < 120 && !Field<bool>(manager, "infiniteWaveActive"); frame++) yield return null;
                manager.CompleteCurrentWave();
                Check(ships[1].IsDestroyed && ships[1].CurrentHealthPoints == 0f, "Wave clear revived the reserve ship");
                manager.MainHeroIsDead();
                Check(f.run.Current.phase == InfiniteRunPhase.RunDefeated && defeat.activeSelf && !f.checkpoint.HasUnfinishedRun, "Existing GameOver did not end Infinite");
            }
            foreach (var ship in ships)
                Near(ship.GetBarrier(ShipBarrierType.Permanent), 0f, "Permanent barrier leaked out of the run");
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

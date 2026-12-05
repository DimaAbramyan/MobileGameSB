using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Localization.Tables;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public static partial class InfiniteModeRegression
{
    public static void BatteryChoicesAndBattleEffects()
    {
        using var scene = new GrazingPreview();
        for (int choice = 0; choice < 3; choice++)
        {
            using var team = new BuffFixture(createGameObject: scene.Create);
            var f = team.f;
            f.config.eventCatalog = EventCatalogFor(f, "battery");
            var eventSector = f.Asset<InfiniteMapConfig>();
            eventSector.routeCount = 1;
            eventSector.combatLayerCount = 1;
            eventSector.nodeTypes = new[] { new InfiniteMapNodeRule { type = InfiniteMapNodeType.Event } };
            var battleSector = f.Asset<InfiniteMapConfig>();
            battleSector.routeCount = 1;
            f.config.sectorConfigurations = new[] { eventSector, battleSector };
            f.Start();
            team.buffs.BindTeam(team.player);
            if (choice == 1) team.Grant(CrystallizationRunBuff.Key);
            Check(f.checkpoint.Capture(team.Snapshot()), "Could not save initial battle");
            CompleteBattle();
            Check(CommitFixtureEvent(f.checkpoint, f.run, -1, -1, out var opened)
                && f.run.TryRestore(opened.infinite, out _), "Battery could not open");
            Check(CommitFixtureEvent(f.checkpoint, f.run, 0, choice, out var resolved)
                && !CommitFixtureEvent(f.checkpoint, f.run, 0, choice, out _), "Choice failed or resolved twice");
            Check(resolved.infinite.activeEvent == null
                && resolved.infinite.sector.nodes[2].state == InfiniteMapNodeState.Available, "Battery did not return to the route");
            Check(f.wallet.Metal == (choice == 2 ? 1000 : 0), "Incorrect metal after one Battery choice");
            Check(resolved.infinite.battleEffects.Count == (choice == 2 ? 0 : 1), "Incorrect saved Battery effect count");
            LoadDisk();
            if (choice == 2) continue;

            int[] expected = choice == 0 ? new[] { 1, 1, 1, 1, 1 } : new[] { 4, 3, 2, 1, 0 };
            for (int battle = 0; battle < expected.Length; battle++)
            {
                Check(f.run.TryPrepareRouteSector(out _), "Next sector was not prepared");
                var node = Array.Find(f.run.Current.sector.nodes, item => item.state == InfiniteMapNodeState.Available);
                Check(node != null && f.run.TrySelectRouteNode(node.id, out _), "Next battle was unavailable");
                var active = team.player.CurrentShip;
                var partner = Array.Find(team.ships, ship => ship != active);
                active.SetHealthPoints(8);
                partner.SetHealthPoints(battle == 0 ? 4 : 8);
                var target = battle == 0 ? partner : active;
                var other = target == active ? partner : active;
                float permanentBefore = target.GetBarrier(ShipBarrierType.Permanent);
                StartEffects();
                float converted = choice == 1 && expected[battle] > 0 ? 1 : 0;
                Near(target.GetBarrier(ShipBarrierType.Permanent), permanentBefore + converted, "Crystallization bypassed");
                Near(target.GetBarrier(ShipBarrierType.Temporary), expected[battle] - converted, "Wrong barrier amount or recipient");
                Near(other.GetBarrier(ShipBarrierType.Temporary), 0f, "Barrier leaked to another ship");

                Check(f.checkpoint.Capture(team.Snapshot()), "Could not save started battle");
                LoadDisk();
                StartEffects();
                Near(target.GetBarrier(ShipBarrierType.Temporary), expected[battle] - converted, "Barrier repeated after recovery");
                Near(target.GetBarrier(ShipBarrierType.Permanent), permanentBefore + converted, "Recovery repeated crystallization");
                if (battle == 0)
                    Check(f.run.Current.battleEffects[0].strength == expected[0], "Load changed the effect strength");
                CompleteBattle();
            }
            Check(f.run.Current.battleEffects.Count == (choice == 0 ? 1 : 0), "Wrong expiry at the battle boundary");
            f.run.Finish(abandoned: choice == 0);
            Check(f.run.Current.battleEffects.Count == 0, "An effect leaked past the run end");

            void StartEffects() => typeof(InfiniteRunService).GetMethod("BeginBattleEffects", Fields)
                .Invoke(f.run, new object[] { team.player });

            void CompleteBattle()
            {
                var state = f.run.Current;
                for (int i = 0; i < state.level.waves.Count; i++)
                    Check(f.run.TryCompleteWave(state.currentLevelIndex, i), "Wave could not finish");
                foreach (var ship in team.ships) ship.RemoveBarrier(ShipBarrierType.Temporary, float.MaxValue);
                f.run.EnterBetweenLevels(team.player);
                f.run.EnterBetweenLevels(team.player);
                Check(f.checkpoint.Capture(team.Snapshot()), "Could not save completed battle");
            }

            void LoadDisk()
            {
                var disk = new SaveManager(f.root);
                using var reader = f.CreateCheckpoint(disk, new PlayerResourceWallet(f.resources, disk), f.run, new TeamSave());
                var saved = reader.Read();
                Check(saved != null && f.run.TryRestore(saved.infinite, out _)
                    && team.player.RestoreRunState(saved.player), "Could not restore saved battle effects");
                team.buffs.BindTeam(team.player);
            }
        }
    }

    public static void BatteryPrefabAndLocalizations()
    {
        var catalog = EventCatalogAsset();
        var definition = Array.Find(catalog.events, item => item.id == "battery");
        Check(definition != null && definition.stages.Length == 1, "Battery is missing from the catalog");
        var stage = definition.FindStage(definition.initialStageId);
        Check(stage.choices.Length == 3, "Battery needs three choices");
        foreach (var locale in new[] { "en", "ru", "de", "es", "fr", "pt-BR", "ja", "zh-Hans" })
        {
            var table = AssetDatabase.LoadAssetAtPath<StringTable>($"Assets/Localization/Tables/UI/UI_{locale}.asset");
            Check(!string.IsNullOrEmpty(table.GetEntry(definition.title.TableEntryReference.Key)?.Value)
                && !string.IsNullOrEmpty(table.GetEntry(stage.description.TableEntryReference.Key)?.Value),
                "Battery title or description missing in " + locale);
            foreach (var choice in stage.choices)
                Check(choice.CompletesEvent && !string.IsNullOrEmpty(table.GetEntry(choice.label.TableEntryReference.Key)?.Value),
                    "Battery choice does not finish or lacks text in " + locale);
        }

        using var scene = new GrazingPreview();
        var host = scene.Create("Isolated Battery UI");
        var view = Object.Instantiate(catalog.eventPrefab, host.transform);
        typeof(InfiniteEventView).GetMethod("Awake", Fields).Invoke(view, null);
        var stageWithoutArt = new InfiniteEventStage { id = stage.id, description = stage.description, choices = stage.choices };
        typeof(InfiniteEventView).GetMethod("Show", Fields).Invoke(view, new object[] { stageWithoutArt, definition.title });
        var image = Field<Image>(view, "illustration");
        int visibleChoices = Array.FindAll(view.GetComponentsInChildren<Button>(true), item => item.gameObject.activeSelf).Length;
        Check(!image.enabled && image.sprite == null && visibleChoices == 3,
            "The shared event view failed with an empty illustration");
    }
}

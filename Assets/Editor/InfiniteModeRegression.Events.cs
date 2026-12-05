using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Localization.Tables;
using Object = UnityEngine.Object;

public static partial class InfiniteModeRegression
{
    private static InfiniteEventCatalog EventCatalogAsset()
    {
        var catalog = AssetDatabase.LoadAssetAtPath<InfiniteEventCatalog>("Assets/Config/Infinite/InfiniteEventCatalog.asset");
        Check(catalog != null, "Missing event catalog");
        return catalog;
    }

    private static InfiniteEventCatalog EventCatalogFor(Fixture fixture, string id)
    {
        var source = EventCatalogAsset();
        var catalog = fixture.Asset<InfiniteEventCatalog>();
        catalog.eventPrefab = source.eventPrefab;
        catalog.events = new[] { Array.Find(source.events, item => item.id == id) };
        return catalog;
    }

    private static bool CommitFixtureEvent(WaveCheckpointService checkpoints, InfiniteRunService run,
        int revision, int choice, out WaveCheckpointData boundary)
    {
        Func<RunBuffDefinition, RunBuffState, bool> canOffer = (definition, state) => definition.CanOffer(null)
            && !definition.RequiresTwoShips && !definition.RequiresLaserWeapon
            && (state?.buffs.Find(buff => buff.id == definition.Id)?.level ?? 0) < definition.MaximumLevel;
        var args = new object[] { "isolated-run", run.Current, 1, revision, choice, null, canOffer, null, null };
        bool accepted = (bool)typeof(WaveCheckpointService).GetMethod("TryCommitEvent", Fields).Invoke(checkpoints, args);
        boundary = (WaveCheckpointData)args[7];
        return accepted;
    }

    public static void EventRewardsAreAtomicAndDeterministic()
    {
        using var scene = new GrazingPreview();
        string expected = null;
        for (int attempt = 0; attempt < 2; attempt++)
        {
            using var f = new Fixture(scene.Create);
            var source = EventCatalogAsset();
            var demo = Object.Instantiate(source.events[0]);
            f.objects.Add(demo);
            var catalog = f.Asset<InfiniteEventCatalog>();
            catalog.eventPrefab = source.eventPrefab;
            catalog.events = new[] { demo };
            f.config.eventCatalog = catalog;
            var sector = f.Asset<InfiniteMapConfig>();
            sector.routeCount = 1;
            sector.combatLayerCount = 1;
            sector.nodeTypes = new[] { new InfiniteMapNodeRule { type = InfiniteMapNodeType.Event } };
            f.config.sectorConfigurations = new[] { sector };

            var hold = demo.FindStage("hold");
            f.content.TryGetHull("isolated-hull", out var hull);
            var package = new InfiniteEventChoice { label = hold.choices[0].label, consequences = new InfiniteEventConsequence[]
            {
                new InfiniteEventResources { metal = 50 }, new InfiniteEventResources { gold = 5 },
                new InfiniteEventResources { metal = -10 }, new InfiniteEventBlueprint { blueprint = hull },
                new InfiniteEventRunBuff { rarity = ContentRarity.Rare },
                new InfiniteEventRunBuff { buffId = "ability-cooldown" },
                new InfiniteEventHull { amount = 2 }, new InfiniteEventHull { amount = -1 },
                new InfiniteEventSectorModifiers { modifiers = new() {
                    new InfiniteSectorModifier { parameter = InfiniteSectorParameter.BudgetSpread, value = 2 },
                    new InfiniteSectorModifier { parameter = InfiniteSectorParameter.BudgetMultiplier, value = .5f }
                } }
            } };
            var rejected = new InfiniteEventChoice { label = hold.choices[0].label, consequences = new InfiniteEventConsequence[]
            {
                new InfiniteEventResources { metal = 10 }, new InfiniteEventHull { amount = -100 },
                new InfiniteEventSectorModifiers { modifiers = new() {
                    new InfiniteSectorModifier { parameter = InfiniteSectorParameter.BudgetSpread, value = 20 }
                } },
                new InfiniteEventResources { gold = -100 }
            } };
            hold.choices = new[] { hold.choices[0], package, rejected };

            f.Start();
            Check(f.checkpoint.Capture(f.Snapshot()), "Could not save start");
            for (int wave = 0; wave < f.run.Current.level.waves.Count; wave++)
                Check(f.run.TryCompleteWave(1, wave), "Wave did not complete");
            f.run.EnterBetweenLevels();
            Check(f.checkpoint.Capture(f.Snapshot()), "Could not save battle victory");
            var unopened = f.run.Current.Copy();
            Check(CommitFixtureEvent(f.checkpoint, f.run, -1, -1, out var opened)
                && f.run.TryRestore(opened.infinite, out _), "Could not open event");
            Check(opened.infinite.eventUsage.Count == 1 && opened.infinite.eventUsage[0].count == 1,
                "Entering did not record event usage before the first choice");
            Check(CommitFixtureEvent(f.checkpoint, f.run, 0, 1, out var entered)
                && f.run.TryRestore(entered.infinite, out _), "Could not enter second stage");

            string before = f.saves.ReadRunState().payloadJson;
            Check(!CommitFixtureEvent(f.checkpoint, f.run, 1, 2, out _)
                && f.wallet.Metal == 0 && f.wallet.Gold == 0 && f.saves.ReadRunState().payloadJson == before,
                "An unaffordable choice partially changed the checkpoint or wallet");
            Check(CommitFixtureEvent(f.checkpoint, f.run, 1, 1, out var finished), "Reward package rejected");
            Check(!CommitFixtureEvent(f.checkpoint, f.run, 1, 1, out _), "Rewards could be repeated using the old live revision");
            Check(f.run.TryRestore(unopened, out _) && !CommitFixtureEvent(f.checkpoint, f.run, -1, -1, out _),
                "A stale map state reopened a completed event");
            var reopened = new SaveManager(f.root);
            var nextRun = new InfiniteRunService(f.config, f.generator, new TemplateInfiniteWaveSource(f.config));
            using var recovery = f.CreateCheckpoint(reopened, new PlayerResourceWallet(f.resources, reopened), nextRun, new TeamSave());
            Check(recovery.TryPrepareContinue() && nextRun.Current.activeEvent == null, "Rewarded event reopened after restarting");
            Check(nextRun.Current.eventUsage.Count == 1 && nextRun.Current.eventUsage[0].count == 1,
                "Choices or reload counted the same event again");
            Check(nextRun.Current.pendingSectorModifiers.Count == 2 && nextRun.Current.pendingSectorModifiers[0].value == 2f
                && nextRun.Current.sector.generationParameters == null, "Event modifiers were lost, duplicated, or applied early");
            var persisted = reopened.ReadProgression();
            Check(persisted.resources.metal == 40 && persisted.resources.gold == 5 && f.wallet.Metal == 40,
                "Wallet rewards/cost did not persist together");
            Check(FragmentRewardService.FindBalance(persisted.content, hull.Id, hull.Rarity)?.amount == hull.FragmentUnlockCost,
                "Blueprint did not provide the fragments used by the existing unlock system");
            Check(finished.player.ships[0].health == 7f && recovery.PendingResume.player.ships[0].health == 7f
                && finished.player.ships[0].shield == 2f, "Hull effects changed the shield or did not survive recovery");
            Check(nextRun.Current.runBuffs.buffs.Exists(buff => buff.id == "ability-cooldown" && buff.level == 1)
                && nextRun.Current.runBuffs.buffs.Count == 2, "Enhancements did not persist");
            var randomBuff = nextRun.Current.runBuffs.buffs[0].id;
            Check(f.config.runBuffCatalog.TryGet(randomBuff, out var definition) && definition.Rarity == ContentRarity.Rare,
                "Random enhancement did not honor the selected rarity");
            if (attempt == 0) expected = randomBuff;
            else Check(expected == randomBuff, "The same node and choices yielded different rewards");
        }
    }

    public static void EventAssetsAndLocalesAreWired()
    {
        var mode = AssetDatabase.LoadAssetAtPath<InfiniteModeConfig>("Assets/Config/Infinite/InfiniteMode.asset");
        var catalog = EventCatalogAsset();
        bool valid = mode.Validate(out string reason);
        Check(mode.eventCatalog == catalog && mode.sectorConfigurations.Length > 0 && valid, reason ?? "Event catalog not assigned");
        var source = catalog.events[0];
        Check(source.stages.Length == 2 && source.stages[0].image != source.stages[1].image, "Stage art is missing or repeated");
        var expected = JsonUtility.ToJson(InfiniteMapGenerator.GenerateTopology(mode.sectorConfigurations[0], 53, catalog));
        var graph = InfiniteMapGenerator.GenerateTopology(mode.sectorConfigurations[0], 53, catalog);
        Check(expected == JsonUtility.ToJson(graph) && Array.Exists(graph.nodes, node => node.type == InfiniteMapNodeType.Event
            && Array.Exists(catalog.events, item => item.id == node.eventData.eventId)),
            "The configured map did not deterministically assign event nodes");
        foreach (var locale in new[] { "en", "ru", "de", "es", "fr", "pt-BR", "ja", "zh-Hans" })
        {
            var table = AssetDatabase.LoadAssetAtPath<StringTable>($"Assets/Localization/Tables/UI/UI_{locale}.asset");
            foreach (var stage in source.stages)
            {
                Check(!string.IsNullOrWhiteSpace(table.GetEntry(stage.description.TableEntryReference.Key)?.Value),
                    "Missing localized stage in " + locale);
                foreach (var choice in stage.choices)
                    Check(!string.IsNullOrWhiteSpace(table.GetEntry(choice.label.TableEntryReference.Key)?.Value),
                        "Missing localized choice in " + locale);
            }
        }
    }
}

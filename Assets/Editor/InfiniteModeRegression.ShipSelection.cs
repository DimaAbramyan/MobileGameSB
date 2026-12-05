using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public static partial class InfiniteModeRegression
{
    public static void ShipSelectionWindowAndRecovery()
    {
        using var scene = new GrazingPreview();
        VerifySelectionWindow(scene);
        foreach (int target in new[] { 0, 1 }) VerifySelectionRecovery(scene, target);
    }

    private static void VerifySelectionWindow(GrazingPreview scene)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<ShipSelection>("Assets/Prefub/UI/ShipSelection.prefab");
        Check(prefab != null, "Selection prefab missing.");
        var host = scene.Create("Selection host").transform;
        var first = scene.Create("First").AddComponent<ParentShip>();
        var second = scene.Create("Second").AddComponent<ParentShip>();
        var ctor = typeof(ShipSelectionCandidate).GetConstructors(Fields).Single();
        ShipSelectionCandidate Candidate(ParentShip ship, string id)
            => (ShipSelectionCandidate)ctor.Invoke(new object[] { id, ship, id, null });
        var team = new[] { Candidate(first, "one"), Candidate(second, "two") };
        ShipSelectionResult result = default;
        int calls = 0;
        ShipSelection Open(ShipSelectionCandidate[] list, Func<ShipSelectionCandidate, bool> rule)
            => ShipSelection.Show(prefab, host, list, ShipSelection.Text("title"), ShipSelection.Text("hullMax", 1),
                rule, answer => { result = answer; calls++; });
        Check(Open(team, _ => false) == null && calls == 1 && result.Outcome == ShipSelectionOutcome.NoEligibleShip,
            "Empty eligibility did not resolve immediately.");
        Check(Open(team, candidate => candidate.Id == "two") == null && calls == 2 && result.Candidate.Id == "two",
            "Two-person team did not auto-select the only eligible ship.");
        Check(Open(new[] { team[0] }, _ => true) == null && calls == 3 && result.Candidate.Id == "one",
            "Single-ship team did not auto-select.");
        var window = Open(team, _ => true);
        Check(window != null && calls == 3, "Two eligible ships did not open the window.");
        var cards = window.GetComponentsInChildren<ShipSelectionCard>();
        Check(cards.Length == 2 && cards.All(item => item.GetComponent<Button>().interactable), "Both cards must be interactive.");
        cards[1].GetComponent<Button>().onClick.Invoke();
        Check(result.Candidate.Id == "two" && calls == 4, "Clicking the second card did not resolve its stable ID.");
        window = Open(team, _ => true);
        Field<Button>(window, "cancel").onClick.Invoke();
        Check(result.Outcome == ShipSelectionOutcome.Cancelled && calls == 5, "Cancellation triggered an effect.");
        window = Open(team, member => !member.Ship.IsDestroyed);
        cards = window.GetComponentsInChildren<ShipSelectionCard>();
        Set(second, "<IsDestroyed>k__BackingField", true);
        cards[1].GetComponent<Button>().onClick.Invoke();
        Check(calls == 5 && !cards[1].GetComponent<Button>().interactable
            && cards[1].GetComponent<CanvasGroup>().alpha < 1f, "An invalid target was not dimmed and blocked.");
        cards[0].GetComponent<Button>().onClick.Invoke();
        Check(result.Candidate.Id == "one" && calls == 6, "First ship could not be selected.");
        Check(Open(team, member => member.Ship.IsDestroyed) == null && calls == 7 && result.Candidate.Id == "two",
            "The window overrode the caller's eligibility for a destroyed ship.");
    }

    private static void VerifySelectionRecovery(GrazingPreview scene, int target)
    {
        using var f = new Fixture(scene.Create);
        var source = EventCatalogAsset();
        var demo = UnityEngine.Object.Instantiate(source.events[0]);
        f.objects.Add(demo);
        f.config.eventCatalog = f.Asset<InfiniteEventCatalog>();
        f.config.eventCatalog.eventPrefab = source.eventPrefab;
        f.config.eventCatalog.events = new[] { demo };
        var stage = demo.FindStage(demo.initialStageId);
        stage.choices = new[] { new InfiniteEventChoice { label = stage.choices[0].label,
            consequences = new InfiniteEventConsequence[] { new InfiniteEventResources { metal = -5 },
                new InfiniteEventRunBuff { buffId = "hull-upgrade", chooseShip = true } } } };
        var map = f.Asset<InfiniteMapConfig>();
        map.routeCount = 1;
        map.combatLayerCount = 1;
        map.nodeTypes = new[] { new InfiniteMapNodeRule { type = InfiniteMapNodeType.Event } };
        f.config.sectorConfigurations = new[] { map };
        f.Start();
        WaveCheckpointData Snapshot()
        {
            var data = f.Snapshot();
            data.loadouts[0].runShipId = "first";
            var clone = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data.loadouts[0]));
            clone.runShipId = "second";
            f.team.AllSavesThatLoaded = data.loadouts = new[] { data.loadouts[0], clone };
            data.player.ships = new[] { data.player.ships[0], new ShipRunState { slot = 1, health = 8, maxHealth = 10, maxShield = 5 } };
            return data;
        }
        Check(f.checkpoint.Capture(Snapshot()), "Initial save failed.");
        for (int wave = 0; wave < f.run.Current.level.waves.Count; wave++)
            Check(f.run.TryCompleteWave(1, wave), "Battle did not complete.");
        f.run.EnterBetweenLevels();
        Check(f.checkpoint.Capture(Snapshot()) && f.saves.UpdateProgression(p => p.resources.metal = 25, true),
            "Could not save battle victory.");
        Check(CommitFixtureEvent(f.checkpoint, f.run, -1, -1, out var opened) && f.run.TryRestore(opened.infinite, out _),
            "Could not open demo event.");
        var intent = new InfiniteShipSelectionIntent { nodeId = 1, revision = 0, action = 0 };
        var save = typeof(WaveCheckpointService).GetMethod("TrySaveShipSelection", Fields);
        bool Queue(bool cancel) => (bool)save.Invoke(f.checkpoint, new object[] { "isolated-run", f.run.Current, intent, cancel });
        Check(Queue(false), "Could not save an open selection.");
        Check(!Queue(false), "The same selection was queued twice.");
        Check(Queue(true), "Could not cancel the saved selection.");
        Check(f.saves.ReadProgression().resources.metal == 25
            && f.checkpoint.Read().player.ships[target].maxHealth == 10f, "Opening or cancelling applied an effect.");
        Check(Queue(false), "Could not reopen the choice.");

        var disk = new SaveManager(f.root);
        var restored = new InfiniteRunService(f.config, f.generator, new TemplateInfiniteWaveSource(f.config));
        using var recovery = f.CreateCheckpoint(disk, new PlayerResourceWallet(f.resources, disk), restored, new TeamSave());
        Check(recovery.TryPrepareContinue() && restored.Current.shipSelection?.action == 0
            && restored.Current.activeEvent != null, "In-progress ship selection was not recovered.");
        var apply = typeof(WaveCheckpointService).GetMethod("TryCommitSelectedEvent", Fields);
        Func<RunBuffDefinition, RunBuffState, bool> eligible = (buff, _) => buff.CanOffer(null);
        bool Apply(string id)
        {
            var args = new object[] { "isolated-run", restored.Current, 1, 0, 0, null, eligible, id, null, null };
            return (bool)apply.Invoke(recovery, args);
        }
        Check(!Apply("stale-id") && disk.ReadProgression().resources.metal == 25, "Unknown ID spent resources.");
        string selectedId = target == 0 ? "first" : "second";
        Check(Apply(selectedId) && !Apply(selectedId), "Selected ship transaction did not apply exactly once.");
        var after = recovery.Read();
        Check(after.player.ships[target].maxHealth == 11f && after.player.ships[1 - target].maxHealth == 10f
            && disk.ReadProgression().resources.metal == 20 && after.infinite.shipSelection == null
            && after.infinite.activeEvent == null, "Effect was applied to the wrong ship or the event did not finish.");
    }
}

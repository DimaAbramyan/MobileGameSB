using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using Object = UnityEngine.Object;

// Typed checks behind reflection proxies: test asmdefs cannot reference Assembly-CSharp.
public static partial class InfiniteModeRegression
{
    const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static void Check(bool value, string reason) { if (!value) throw new InvalidOperationException(reason); }
    static void Set(object target, string name, object value)
    {
        for (var type = target.GetType(); type != null; type = type.BaseType)
        {
            var field = type.GetField(name, Fields);
            if (field == null) continue;
            field.SetValue(target, value); return;
        }
        throw new MissingFieldException(target.GetType().Name, name);
    }
    static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, Fields).GetValue(target);
    static string Sequence(InfiniteLevelPlan plan) => string.Join("|", plan.waves.Select(w => w.templateId));

    sealed class Fixture : IDisposable
    {
        public readonly List<Object> objects = new();
        public readonly InfiniteModeConfig config;
        public readonly TemplateInfiniteLevelGenerator generator = new();
        public readonly InfiniteRunService run;
        public readonly string root;
        public readonly SaveManager saves;
        public readonly ResourceCatalog resources;
        public readonly PlayerResourceWallet wallet;
        public readonly WaveCheckpointService checkpoint;
        public readonly TeamSave team = new();
        public readonly LevelCatalog levels;
        public readonly ContentCatalogService content;
        readonly LevelConfig oldLevel = LevelLoader.SelectedLevelConfig;
        readonly int oldIndex = LevelLoader.LevelIndex;
        readonly string oldName = LevelLoader.LevelName;
        readonly LevelDifficulty oldDifficulty = LevelLoader.SelectedDifficulty;
        readonly BattleMode oldMode = LevelLoader.SelectedMode;
        public T Asset<T>() where T : ScriptableObject { var value = ScriptableObject.CreateInstance<T>(); objects.Add(value); return value; }
        private readonly Func<string, GameObject> createGameObject;
        public GameObject Go(string name)
        {
            var value = createGameObject != null ? createGameObject(name) : new GameObject(name);
            value.SetActive(false);
            objects.Add(value);
            return value;
        }
        public Fixture(Func<string, GameObject> createGameObject = null)
        {
            this.createGameObject = createGameObject;
            config = Asset<InfiniteModeConfig>(); config.catalog = Asset<InfiniteWaveCatalog>();
            config.environment = Asset<LevelConfig>(); config.difficulty = Asset<InfiniteDifficultyProfile>();
            config.catalog.id = "isolated-catalog"; config.difficulty.id = "isolated-profile";
            for (int i = 0; i < 3; i++)
            {
                var wave = Go("Isolated wave " + i); wave.AddComponent<Wave>();
                config.catalog.templates.Add(new InfiniteWaveTemplate { id = "template-" + i, prefab = wave });
            }
            Set(config.environment, "waves", config.catalog.templates.Select(t => t.prefab).ToArray());
            run = new InfiniteRunService(config, generator, new TemplateInfiniteWaveSource(config));
            root = Path.Combine(Path.GetTempPath(), "InfiniteModeTests", Guid.NewGuid().ToString("N"));
            saves = new SaveManager(root);
            resources = Asset<ResourceCatalog>();
            foreach (var kind in new[] { ResourceKind.Metal, ResourceKind.Gold, ResourceKind.Chip })
            {
                var definition = Asset<ResourceDefinition>(); Set(definition, "kind", kind);
                Set(resources, kind.ToString().ToLowerInvariant(), definition);
            }
            wallet = new PlayerResourceWallet(resources, saves);
            levels = Asset<LevelCatalog>();
            var hulls = Asset<HullCatalog>(); var weapons = Asset<WeaponCatalog>();
            var hull = Asset<HullContentDefinition>(); Set(hull, "id", "isolated-hull");
            var data = Asset<ShipData>(); Set(data, "shipId", 1); Set(hull, "data", data);
            Set(hull, "gameplayPrefab", Go("Isolated hull")); Set(hulls, "hulls", new List<HullContentDefinition> { hull });
            content = new ContentCatalogService(hulls, weapons);
            checkpoint = CreateCheckpoint(saves, wallet, run, team);
        }
        public WaveCheckpointService CreateCheckpoint(SaveManager save, PlayerResourceWallet resourceWallet, InfiniteRunService session, TeamSave loadouts)
        {
            var result = new WaveCheckpointService(save, resourceWallet, levels, loadouts, content);
            Set(result, "infinite", session);
            return result;
        }
        public void Start(int seed = 53) { Check(run.TryStartNew(seed, out string reason), reason); }
        public InfiniteLevelPlan Generate(int seed = 53, long level = 1) => generator.Generate(seed, level, config.difficulty.Snapshot(), config.catalog);
        public WaveCheckpointData Snapshot()
        {
            var loadouts = new[] { new SaveData { hullContentId = "isolated-hull", shipId = 1, WeaponData = Array.Empty<WeaponDataSer>() } };
            team.AllSavesThatLoaded = loadouts;
            return new WaveCheckpointData { mode = BattleMode.Infinite, infinite = run.Current.Copy(), runId = "isolated-run",
                seed = run.Current.runSeed, waveIndex = run.Current.currentWaveIndex, loadouts = loadouts,
                player = new PlayerRunState { activeSlot = 0, teamLevel = ParentShip.MinWeaponLevel,
                    ships = new[] { new ShipRunState { slot = 0, health = 6, shield = 2, maxHealth = 10, maxShield = 5 } } } };
        }
        public void Dispose()
        {
            checkpoint.Dispose();
            // Terminal test objects must not write through WaveManager.OnDestroy.
            for (int i = objects.Count - 1; i >= 0; i--) if (objects[i] != null) Object.DestroyImmediate(objects[i]);
            LevelLoader.SelectedLevelConfig = oldLevel; LevelLoader.LevelIndex = oldIndex; LevelLoader.LevelName = oldName;
            typeof(LevelLoader).GetField("<SelectedDifficulty>k__BackingField", Fields).SetValue(null, oldDifficulty);
            typeof(LevelLoader).GetField("<SelectedMode>k__BackingField", Fields).SetValue(null, oldMode);
            string prefix = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "InfiniteModeTests")) + Path.DirectorySeparatorChar;
            if (Directory.Exists(root) && Path.GetFullPath(root).StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) Directory.Delete(root, true);
        }
    }

    public static void Determinism()
    {
        using var f = new Fixture();
        string expected = JsonUtility.ToJson(f.Generate(53, 31));
        Check(expected == JsonUtility.ToJson(f.Generate(53, 31)), "Identical generation input differs");
        f.config.catalog.templates.Reverse();
        Check(expected == JsonUtility.ToJson(f.Generate(53, 31)), "Reordered catalog changed generation");
    }
    public static void SeedsAndRange()
    {
        using var f = new Fixture(); var sequences = new HashSet<string>(); var counts = new HashSet<int>();
        for (int seed = 0; seed < 128; seed++)
        {
            var plan = f.Generate(seed); Check(plan.waves.Count >= 4 && plan.waves.Count <= 7, "Wave count outside 4–7");
            sequences.Add(Sequence(plan)); counts.Add(plan.waves.Count);
            for (int i = 1; i < plan.waves.Count; i++) Check(plan.waves[i].templateId != plan.waves[i - 1].templateId, "Avoidable immediate repeat");
        }
        Check(sequences.Count > 1 && counts.Count == 4, "Seeds do not provide diverse wave orders/counts");
    }
    public static void IndependentLevelsAndRandom()
    {
        using var f = new Fixture(); string expected = JsonUtility.ToJson(f.Generate(97, 1000001));
        for (int i = 1; i < 50; i++) f.Generate(97, i);
        Check(JsonUtility.ToJson(f.Generate(97, 1000001)) == expected, "Level depends on previous generator calls");
        var original = UnityEngine.Random.state;
        try
        {
            UnityEngine.Random.InitState(193); float value = UnityEngine.Random.value;
            UnityEngine.Random.InitState(193); f.Generate();
            Check(UnityEngine.Random.value == value, "Generator consumed global Unity Random");
        }
        finally { UnityEngine.Random.state = original; }
    }
    public static void ImmutableSources()
    {
        using var f = new Fixture();
        string catalog = JsonUtility.ToJson(f.config.catalog), profile = JsonUtility.ToJson(f.config.difficulty);
        var waves = f.config.catalog.templates.Select(t => JsonUtility.ToJson(t.prefab.GetComponent<Wave>())).ToArray();
        for (int i = 0; i < 20; i++) f.Generate(i, i + 1);
        Check(JsonUtility.ToJson(f.config.catalog) == catalog && JsonUtility.ToJson(f.config.difficulty) == profile, "Generation mutated source configuration");
        Check(waves.SequenceEqual(f.config.catalog.templates.Select(t => JsonUtility.ToJson(t.prefab.GetComponent<Wave>()))), "Generation mutated wave prefabs");
    }
    public static void SmallAndInvalidCatalogs()
    {
        using var f = new Fixture(); f.config.catalog.templates.RemoveRange(1, 2);
        Check(f.Generate().waves.All(w => w.templateId == "template-0"), "One-entry pool failed");
        f.config.catalog.templates.Clear(); bool rejected = false;
        try { f.Generate(); } catch (InvalidOperationException) { rejected = true; }
        Check(rejected, "Empty eligible pool accepted");
        f.config.catalog.templates.Add(new InfiniteWaveTemplate { id = "broken", weight = float.NaN });
        Check(!f.config.catalog.Validate(out _), "Non-finite weight accepted");
        f.config.catalog.templates[0].weight = -1;
        Check(!f.config.catalog.Validate(out _), "Negative weight accepted");
    }
    public static void WeightsAndConstraints()
    {
        using var f = new Fixture(); int baseline = 0, weighted = 0;
        for (int i = 0; i < 512; i++) if (f.Generate(i).waves[0].templateId == "template-0") baseline++;
        f.config.catalog.templates[0].weight = 100;
        for (int i = 0; i < 512; i++) if (f.Generate(i).waves[0].templateId == "template-0") weighted++;
        Check(weighted > 460 && weighted > baseline * 2, "Selection weights are not reflected in first-wave distribution");
        f.config.catalog.templates[0].minimumThreat = 100;
        f.config.catalog.templates[1].mechanics = InfiniteMechanics.Lasers;
        f.config.difficulty.allowedMechanics = InfiniteMechanics.Basic;
        Check(f.Generate().waves.All(w => w.templateId == "template-2"), "Threat/mechanic constraints ignored");
    }
    public static void PhasesAndDuplicateCompletion()
    {
        using var f = new Fixture(); f.Start(); int boundaries = 0; f.run.BetweenLevelsEntered += () => boundaries++;
        int count = f.run.Current.level.waves.Count;
        for (int i = 0; i < count; i++)
        {
            Check(f.run.TryCompleteWave(1, i), "Expected completion refused");
            Check(!f.run.TryCompleteWave(1, i), "Duplicate completion advanced run");
        }
        f.run.AutoContinueBetweenLevels = false;
        f.run.EnterBetweenLevels(); f.run.EnterBetweenLevels(); Check(boundaries == 1, "Duplicate between-level event");
        Check(!f.run.TryPrepareNextLevel(out _) && f.run.Current.currentLevelIndex == 1, "Future UI continuation gate ignored");
        f.run.RequestContinue();
        Check(f.run.TryPrepareNextLevel(out _) && f.run.Current.currentLevelIndex == 2, "Next level did not start");
        Check(!f.run.TryPrepareNextLevel(out _) && f.run.Current.currentLevelIndex == 2, "Duplicate level transition");
        f.run.Finish(false); f.run.Finish(true); Check(f.run.Current.phase == InfiniteRunPhase.RunDefeated, "Terminal phase changed twice");
    }
    public static void SavedPlanSurvivesCatalogChanges()
    {
        using var f = new Fixture(); f.Start(); var saved = f.run.Current.Copy(); string order = Sequence(saved.level);
        f.config.catalog.version++; f.config.catalog.templates.Reverse();
        foreach (var entry in f.config.catalog.templates) { entry.weight *= 7; entry.enabled = false; }
        Check(f.run.TryRestore(saved, out _) && Sequence(f.run.Current.level) == order, "Saved plan was rerolled after weight/order changes");
        f.config.catalog.Find(saved.level.waves[0].templateId).version++;
        Check(!f.run.TryRestore(saved, out _), "Incompatible template revision silently restored");
    }
    public static void PersistenceAndLootIsolation()
    {
        using var f = new Fixture(); f.Start(); string before = JsonUtility.ToJson(f.saves.ReadSnapshot().progression.levels);
        Check(f.checkpoint.Capture(f.Snapshot()), "Cannot save Infinite checkpoint"); f.checkpoint.BeginBattle(); f.wallet.Add(ResourceKind.Metal, 9);
        f.saves.Flush();
        var restoredSave = new SaveManager(f.root); var restoredWallet = new PlayerResourceWallet(f.resources, restoredSave);
        var restoredRun = new InfiniteRunService(f.config, f.generator, new TemplateInfiniteWaveSource(f.config));
        using var restored = f.CreateCheckpoint(restoredSave, restoredWallet, restoredRun, new TeamSave());
        Check(restored.TryPrepareContinue(), "Cannot restore persisted Infinite checkpoint");
        Check(restoredRun.Current.runSeed == 53 && Sequence(restoredRun.Current.level) == Sequence(f.run.Current.level), "Run seed/order changed across reload");
        Check(restoredWallet.Metal == 0 && restored.TryPrepareContinue() && restoredWallet.Metal == 0, "Interrupted-wave loot paid twice");
        Check(restored.PendingResume.player.ships[0].health == 6 && restored.PendingResume.player.ships[0].shield == 2, "Saved ship state changed");
        Check(JsonUtility.ToJson(restoredSave.ReadSnapshot().progression.levels) == before && restoredWallet.Gold == 0 && restoredWallet.Chip == 0, "Infinite modified Classic completion/rewards");
    }
    public static void RecoveryAtCompletedLevelBoundary()
    {
        using var f = new Fixture(); f.Start();
        Check(f.checkpoint.Capture(f.Snapshot()), "Cannot store initial battle checkpoint");
        int count = f.run.Current.level.waves.Count;
        for (int i = 0; i < count; i++) f.run.TryCompleteWave(1, i);
        f.run.EnterBetweenLevels(); Check(f.checkpoint.Capture(f.Snapshot()), "Cannot store completed-level boundary");
        var restoredRun = new InfiniteRunService(f.config, f.generator, new TemplateInfiniteWaveSource(f.config));
        var restoredSave = new SaveManager(f.root);
        using var restored = f.CreateCheckpoint(restoredSave, new PlayerResourceWallet(f.resources, restoredSave), restoredRun, new TeamSave());
        Check(restored.TryPrepareContinue() && restoredRun.Current.phase == InfiniteRunPhase.BetweenLevels, "Boundary phase lost on reload");
        Check(restoredRun.TryPrepareNextLevel(out _) && restoredRun.Current.currentLevelIndex == 2 && restoredRun.Current.currentWaveIndex == 0, "Completed level replayed on recovery");
        Check(!restoredRun.TryPrepareNextLevel(out _), "Recovery advanced next level twice");
    }
    public static void LegacyAndUnknownContent()
    {
        using var f = new Fixture();
        Check(JsonUtility.FromJson<WaveCheckpointData>("{\"version\":1,\"runId\":\"classic\"}").mode == BattleMode.Classic, "Old checkpoint no longer defaults to Classic");
        f.Start(); Check(f.checkpoint.Capture(f.Snapshot()), "Cannot store source checkpoint");
        f.config.catalog.templates.RemoveAll(t => t.id == f.run.Current.level.waves[0].templateId);
        Check(f.checkpoint.Read() == null && !f.checkpoint.TryPrepareContinue() && f.checkpoint.HasUnfinishedRun, "Missing saved template was rerolled or discarded");
        Check(f.checkpoint.Abandon() && !f.checkpoint.HasUnfinishedRun, "Invalid run cannot be explicitly abandoned");
    }
}

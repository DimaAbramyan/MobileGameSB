using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

// Reflection keeps the existing Assembly-CSharp/test asmdef boundary intact.
public sealed class LevelRewardsTests
{
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    readonly List<UnityEngine.Object> objects = new();
    readonly string[] scoreFields = { "Points", "MaxPoints", "Bonuses", "MaxBonuses" };
    readonly float[] oldScores = new float[4];
    string root;
    object saves, wallet, progress, manager, oldLevel;
    ScriptableObject level;
    float oldScale;

    static Type T(string name) => Type.GetType(name + ", Assembly-CSharp", true);
    static object New(string name, params object[] args) => Activator.CreateInstance(T(name), args);
    static object Get(object obj, string name) => obj.GetType().GetProperty(name, Flags).GetValue(obj);
    static void Set(object obj, string name, object value) => obj.GetType().GetField(name, Flags).SetValue(obj, value);
    static object Call(object obj, string name, params object[] args)
    {
        foreach (var method in obj.GetType().GetMethods(Flags))
        {
            var parameters = method.GetParameters();
            if (method.Name != name || parameters.Length != args.Length) continue;
            bool match = true;
            for (int i = 0; i < args.Length; i++)
                if (args[i] != null && !parameters[i].ParameterType.IsInstanceOfType(args[i])) match = false;
            if (match) return method.Invoke(obj, args);
        }
        throw new MissingMethodException(name);
    }
    static ScriptableObject Asset(string name, List<UnityEngine.Object> owned)
    {
        var asset = ScriptableObject.CreateInstance(T(name)); owned.Add(asset); return asset;
    }
    public static object CreateWallet(object saves, List<UnityEngine.Object> owned)
    {
        var catalog = Asset("ResourceCatalog", owned);
        foreach (string kind in new[] { "Metal", "Gold", "Chip" })
        {
            var definition = Asset("ResourceDefinition", owned);
            Set(definition, "kind", Enum.Parse(T("ResourceKind"), kind));
            Set(catalog, kind.ToLowerInvariant(), definition);
        }
        return New("PlayerResourceWallet", catalog, saves);
    }
    GameObject Object(string name)
    {
        var go = new GameObject(name); objects.Add(go); return go;
    }
    object CreateManager()
    {
        var host = Object("Reward fixture manager"); host.SetActive(false);
        var component = host.AddComponent(T("WaveManager")); ((Behaviour)component).enabled = false;
        var victory = Object("Reward fixture victory"); victory.SetActive(false);
        var defeat = Object("Reward fixture defeat"); defeat.SetActive(false);
        Set(component, "levelProgressService", progress); Set(component, "resourceWallet", wallet);
        Set(component, "EndGame", victory); Set(component, "GameOver", defeat); Set(component, "enableDebugLogs", false);
        host.SetActive(true);
        return component;
    }
    void ConfigureServices()
    {
        saves = New("SaveManager", root);
        wallet = CreateWallet(saves, objects);
        progress = New("LevelProgressService", saves);
        Set(manager, "levelProgressService", progress); Set(manager, "resourceWallet", wallet);
    }
    Component OpenWindow(out Component title, out Component points)
    {
        var textType = Type.GetType("UnityEngine.UI.Text, UnityEngine.UI", true);
        var go = Object("Recreated EndGame window"); go.SetActive(false);
        title = go.AddComponent(textType); Text(title, "Level ");
        points = Object("Points text").AddComponent(textType); Text(points, "Points: ");
        var bonuses = Object("Bonuses text").AddComponent(textType); Text(bonuses, "Bonuses: ");
        var window = go.AddComponent(T("EndGame"));
        Set(window, "Points", points); Set(window, "Bonuses", bonuses);
        Call(window, "Construct", manager);
        go.SetActive(true);
        return window;
    }
    static void Text(Component text, string value) => text.GetType().GetProperty("text").SetValue(text, value);
    static string Text(Component text) => (string)text.GetType().GetProperty("text").GetValue(text);
    object Result => Get(manager, "CompletionResult");
    void Win() => Call(manager, "ReturnToMap");
    void AssertRewards(object targetWallet, int gold, int chips)
    {
        Assert.That(Get(targetWallet, "Gold"), Is.EqualTo(gold));
        Assert.That(Get(targetWallet, "Chip"), Is.EqualTo(chips));
    }
    [SetUp] public void Setup()
    {
        root = Path.Combine(Path.GetTempPath(), "GameLevelRewardTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        oldScale = Time.timeScale;
        oldLevel = T("LevelLoader").GetField("SelectedLevelConfig").GetValue(null);
        for (int i = 0; i < scoreFields.Length; i++)
        {
            oldScores[i] = (float)T("PointsCollector").GetField(scoreFields[i]).GetValue(null);
            T("PointsCollector").GetField(scoreFields[i]).SetValue(null, (i + 1) * 10f);
        }
        level = Asset("LevelConfig", objects);
        Set(level, "id", (int)T("LevelLoader").GetField("LevelIndex").GetValue(null));
        Set(level, "goldReward", 100); Set(level, "coreReward", 7);
        var placeholder = Object("Reward fixture wave"); placeholder.SetActive(false);
        Set(level, "waves", new[] { placeholder });
        T("LevelLoader").GetField("SelectedLevelConfig").SetValue(null, level);
        saves = New("SaveManager", root); wallet = CreateWallet(saves, objects); progress = New("LevelProgressService", saves);
        manager = CreateManager();
    }
    [TearDown] public void Cleanup()
    {
        T("LevelLoader").GetField("SelectedLevelConfig").SetValue(null, oldLevel);
        for (int i = 0; i < scoreFields.Length; i++) T("PointsCollector").GetField(scoreFields[i]).SetValue(null, oldScores[i]);
        for (int i = objects.Count - 1; i >= 0; i--) if (objects[i] != null) UnityEngine.Object.DestroyImmediate(objects[i]);
        objects.Clear(); Time.timeScale = oldScale;
        if (root != null && Path.GetFullPath(root).StartsWith(Path.Combine(Path.GetTempPath(), "GameLevelRewardTests") + Path.DirectorySeparatorChar))
            Directory.Delete(root, true);
    }
    [Test] public void NormalVictoryGrantsAndPersistsRewardsWithoutOpeningWindow()
    {
        Win();
        AssertRewards(wallet, 100, 7);
        Assert.That(Call(progress, "IsLevelCompleted", level), Is.True);
        Assert.That(Get(Result, "RewardsApplied"), Is.True);
        Assert.That(Get(Result, "PersistenceStatus").ToString(), Is.EqualTo("Saved"));
        var restored = New("SaveManager", root);
        AssertRewards(CreateWallet(restored, objects), 100, 7);
        Assert.That(Call(New("LevelProgressService", restored), "IsLevelCompleted", level), Is.True);
    }
    [Test] public void ReopenedAndRecreatedWindowsUseSameFrozenResult()
    {
        Win(); var result = Result;
        var window = OpenWindow(out var title, out var points);
        string expectedTitle = Text(title), expectedPoints = Text(points);
        T("PointsCollector").GetField("Points").SetValue(null, 999f);
        window.gameObject.SetActive(false); window.gameObject.SetActive(true);
        Assert.That(Text(title), Is.EqualTo(expectedTitle)); Assert.That(Text(points), Is.EqualTo(expectedPoints));
        UnityEngine.Object.DestroyImmediate(window.gameObject);
        OpenWindow(out var newTitle, out var newPoints);
        Assert.That(Text(newTitle), Is.EqualTo(expectedTitle)); Assert.That(Text(newPoints), Is.EqualTo(expectedPoints));
        Assert.That(Result, Is.SameAs(result)); AssertRewards(wallet, 100, 7);
    }
    [Test] public void DuplicateVictoryAndCommitDoNotReapplyRewards()
    {
        Win(); var result = Result;
        Win(); Call(manager, "CompleteCurrentWave"); Call(result, "Commit");
        Assert.That(Result, Is.SameAs(result)); AssertRewards(wallet, 100, 7);
    }
    [Test] public void AnotherSuccessfulRunGetsGoldButNotFirstCompletionChips()
    {
        Win(); Assert.That(Get(Result, "AlreadyCompleted"), Is.False);
        manager = CreateManager(); Win();
        Assert.That(Get(Result, "AlreadyCompleted"), Is.True);
        Assert.That(Get(Result, "ChipReward"), Is.EqualTo(0)); AssertRewards(wallet, 200, 7);
        AssertRewards(CreateWallet(New("SaveManager", root), objects), 200, 7);
    }
    [Test] public void FirstCompletionBonusRemainsSeparateForEachDifficulty()
    {
        Win();
        Set(level, "difficulty", Enum.Parse(T("LevelDifficulty"), "Hard"));
        manager = CreateManager(); Win(); Assert.That(Get(Result, "AlreadyCompleted"), Is.False);
        AssertRewards(wallet, 200, 14);
        manager = CreateManager(); Win(); Assert.That(Get(Result, "AlreadyCompleted"), Is.True);
        AssertRewards(wallet, 300, 14);
    }
    [Test] public void FailedWriteRetryAndWindowRecreationNeverGrantTwice()
    {
        Call(saves, "InitializeProfile");
        string path = (string)Get(saves, "ProfilePath"); Directory.CreateDirectory(path + ".tmp");
        Win(); var result = Result;
        Assert.That(Get(result, "PersistenceStatus").ToString(), Is.EqualTo("PendingRetry"));
        Assert.That(Get(saves, "IsDirty"), Is.True); AssertRewards(wallet, 100, 7);
        Assert.That(Call(progress, "IsLevelCompleted", level), Is.True);
        var window = OpenWindow(out var title, out _);
        Assert.That(Text(title), Does.Contain("\u043f\u043e\u0432\u0442\u043e\u0440\u043d\u043e\u0439"));
        Win(); Call(result, "Commit"); Assert.That(Call(saves, "Flush"), Is.False);
        AssertRewards(wallet, 100, 7);
        Directory.Delete(path + ".tmp"); Assert.That(Call(saves, "Flush"), Is.True);
        Assert.That(Get(result, "PersistenceStatus").ToString(), Is.EqualTo("Saved"));
        Assert.That(Text(title), Is.EqualTo("Level " + Get(result, "LevelIndex")));
        UnityEngine.Object.DestroyImmediate(window.gameObject); OpenWindow(out _, out _);
        AssertRewards(wallet, 100, 7);
        var restored = New("SaveManager", root);
        AssertRewards(CreateWallet(restored, objects), 100, 7);
        Assert.That(Call(New("LevelProgressService", restored), "IsLevelCompleted", level), Is.True);
    }
    [Test] public void ReadOnlyDisplaysResultWithoutGrantingOrRegisteringCompletion()
    {
        string path = Path.Combine(root, "Saves", "Profile", "player.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        const string future = "{\"formatVersion\":999,\"progression\":{}}";
        File.WriteAllText(path, future); ConfigureServices();
        Win(); Win(); Call(Result, "Commit");
        var window = OpenWindow(out var title, out _);
        Assert.That(Get(Result, "PersistenceStatus").ToString(), Is.EqualTo("ReadOnly"));
        Assert.That(Get(Result, "RewardsApplied"), Is.False); AssertRewards(wallet, 0, 0);
        Assert.That(Call(progress, "IsLevelCompleted", level), Is.False);
        Assert.That(Text(title), Does.Contain("\u043d\u0435 \u043d\u0430\u0447\u0438\u0441\u043b\u0435\u043d\u044b"));
        Call(progress, "MarkLevelCompleted", level);
        Assert.That(Call(progress, "IsLevelCompleted", level), Is.False);
        Assert.That(Call(saves, "Flush"), Is.False); Assert.That(File.ReadAllText(path), Is.EqualTo(future));
        window.gameObject.SetActive(false); window.gameObject.SetActive(true); AssertRewards(wallet, 0, 0);
    }
    [Test] public void DefeatAndOpeningUiBeforeVictoryDoNotGrantVictoryRewards()
    {
        OpenWindow(out _, out _); AssertRewards(wallet, 0, 0);
        Call(manager, "MainHeroIsDead"); Win();
        Assert.That(Result, Is.Null); AssertRewards(wallet, 0, 0);
        Assert.That(Call(progress, "IsLevelCompleted", level), Is.False);
    }
}

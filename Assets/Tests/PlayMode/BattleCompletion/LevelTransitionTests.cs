using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class LevelTransitionTests
{
    const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    readonly List<UnityEngine.Object> objects = new();
    object catalog, progress, button, first, second, third, previousConfig, previousDifficulty;
    int previousIndex;
    string previousName, root;
    static Type T(string name) => Type.GetType(name + ", Assembly-CSharp", true);
    static void Set(object obj, string field, object value) => obj.GetType().GetField(field, F).SetValue(obj, value);
    static object Call(object obj, string method, params object[] args) => obj.GetType().GetMethod(method, F).Invoke(obj, args);
    static object Static(string method, params object[] args) => T("LevelLoader").GetMethod(method, F).Invoke(null, args);
    static object Selected => T("LevelLoader").GetField("SelectedLevelConfig").GetValue(null);
    ScriptableObject Asset(string type)
    {
        var asset = ScriptableObject.CreateInstance(T(type)); objects.Add(asset); return asset;
    }
    object Level(int id, string difficulty = "Normal")
    {
        var level = Asset("LevelConfig"); Set(level, "id", id);
        Set(level, "difficulty", Enum.Parse(T("LevelDifficulty"), difficulty)); return level;
    }
    object Definition(object level)
    {
        var definition = Asset("LevelDefinitionConfig"); Set(definition, "normal", level); return definition;
    }
    void Definitions(params object[] entries)
    {
        var array = Array.CreateInstance(T("LevelDefinitionConfig"), entries.Length);
        for (int i = 0; i < entries.Length; i++) array.SetValue(entries[i], i);
        Set(catalog, "levelDefinitions", array);
    }
    bool Prepare(bool repeat = false) => (bool)Call(button, "TryPrepareBattleTransition", repeat);
    [SetUp] public void Setup()
    {
        previousConfig = Selected;
        previousIndex = (int)T("LevelLoader").GetField("LevelIndex").GetValue(null);
        previousName = (string)T("LevelLoader").GetField("LevelName").GetValue(null);
        previousDifficulty = T("LevelLoader").GetProperty("SelectedDifficulty").GetValue(null);
        root = Path.Combine(Path.GetTempPath(), "GameLevelTransitionTests", Guid.NewGuid().ToString("N"));
        var saves = Activator.CreateInstance(T("SaveManager"), root);
        progress = Activator.CreateInstance(T("LevelProgressService"), saves);
        catalog = Asset("LevelCatalog"); first = Level(10); second = Level(30); third = Level(50);
        Definitions(Definition(first), Definition(second), Definition(third));
        var go = new GameObject("Transition fixture"); objects.Add(go); button = go.AddComponent(T("LoadLevel"));
        Set(button, "levelCatalog", catalog); Set(button, "progressService", progress);
        Static("SelectLevel", first);
    }
    [TearDown] public void Cleanup()
    {
        T("LevelLoader").GetField("SelectedLevelConfig").SetValue(null, previousConfig);
        T("LevelLoader").GetField("LevelIndex").SetValue(null, previousIndex);
        T("LevelLoader").GetField("LevelName").SetValue(null, previousName);
        T("LevelLoader").GetField("<SelectedDifficulty>k__BackingField", F).SetValue(null, previousDifficulty);
        for (int i = objects.Count - 1; i >= 0; i--) UnityEngine.Object.DestroyImmediate(objects[i]);
        objects.Clear();
        if (Directory.Exists(root) && Path.GetFullPath(root).StartsWith(Path.Combine(Path.GetTempPath(), "GameLevelTransitionTests") + Path.DirectorySeparatorChar))
            Directory.Delete(root, true);
    }
    [Test] public void NextUsesCatalogOrderAndNonContiguousIds()
    {
        Definitions(Definition(first), Definition(third), Definition(second));
        Assert.That(Prepare(), Is.True); Assert.That(Selected, Is.SameAs(third));
    }
    [Test] public void LastLevelLeavesSelectionIntact()
    {
        Static("SelectLevel", third); Assert.That(Prepare(), Is.False); Assert.That(Selected, Is.SameAs(third));
    }
    [Test] public void UnknownIdCannotUseDefaultDefinition()
    {
        Set(catalog, "defaultLevelDefinition", Definition(first)); var unknown = Level(999); Static("SelectLevel", unknown);
        Assert.That(Prepare(), Is.False); Assert.That(Selected, Is.SameAs(unknown));
        var args = new object[] { 999, Enum.Parse(T("LevelDifficulty"), "Normal"), null };
        Assert.That(Call(catalog, "TryGetLevel", args), Is.False); Assert.That(args[2], Is.Null);
    }
    [Test] public void MissingDifficultyDoesNotFallBackOrSkipALevel()
    {
        var hard = Level(10, "Hard"); var definition = Definition(first); Set(definition, "hard", hard);
        Definitions(definition, Definition(second), Definition(third)); Static("SelectLevel", hard);
        Assert.That(Prepare(), Is.False); Assert.That(Selected, Is.SameAs(hard));
    }
    [Test] public void SupportedDifficultyIsPreserved()
    {
        var hard1 = Level(10, "Hard"); var hard2 = Level(30, "Hard");
        var d1 = Definition(first); var d2 = Definition(second); Set(d1, "hard", hard1); Set(d2, "hard", hard2);
        Definitions(d1, d2); Static("SelectLevel", hard1);
        Assert.That(Prepare(), Is.True); Assert.That(Selected, Is.SameAs(hard2));
    }
    [Test] public void LockedNextLevelIsRejectedUntilRequirementIsCompleted()
    {
        Set(second, "requiredLevel", first);
        Assert.That(Prepare(), Is.False); Assert.That(Selected, Is.SameAs(first));
        progress.GetType().GetMethod("MarkLevelCompleted", new[] { T("LevelConfig") }).Invoke(progress, new[] { first });
        Assert.That(Prepare(), Is.True); Assert.That(Selected, Is.SameAs(second));
    }
    [Test] public void RepeatedTransitionCannotSkipAnotherLevel()
    {
        Assert.That(Prepare(), Is.True); Assert.That(Prepare(), Is.False); Assert.That(Selected, Is.SameAs(second));
    }
    [Test] public void RepeatValidatesCurrentConfigWithoutAdvancing()
    {
        Assert.That(Prepare(true), Is.True); Assert.That(Selected, Is.SameAs(first));
        Assert.That(Prepare(true), Is.False);
    }
}

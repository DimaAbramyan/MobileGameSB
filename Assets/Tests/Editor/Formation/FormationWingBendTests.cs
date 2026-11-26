using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed class FormationWingBendTests
{
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    GameObject root;
    Component wave, formation;
    object config;
    Editor editor;
    static Type T(string name, bool editorType = false) => Type.GetType(name + (editorType ? ", Assembly-CSharp-Editor" : ", Assembly-CSharp"), true);
    static object Call(object target, string name, params object[] args)
    {
        foreach (var method in target.GetType().GetMethods(Flags))
            if (method.Name == name && method.GetParameters().Length == args.Length)
                return method.Invoke(target, args);
        throw new MissingMethodException(name);
    }
    static void Set(object target, string name, object value) => target.GetType().GetField(name, Flags).SetValue(target, value);
    static object Get(object target, string name) => target.GetType().GetField(name, Flags).GetValue(target);
    static object E(string type, string value) => Enum.Parse(T(type), value);
    static void Near(Vector3 actual, Vector3 expected) => Assert.That(Vector3.Distance(actual, expected), Is.LessThan(.0001f), actual + " vs " + expected);

    [SetUp] public void Setup()
    {
        root = new GameObject("Wing Bend verification");
        wave = root.AddComponent(T("DirectedEnemySubWave"));
        formation = root.AddComponent(T("DirectedWaveFormationBehaviour"));
        Call(wave, "SetFormationBehaviour", formation);
        config = formation.GetType().GetProperty("Configuration").GetValue(formation);
        Set(config, "enemyCount", 5); Set(config, "spacing", Vector2.one);
        Set(config, "formationCenter", Vector3.zero);
        Set(config, "formationCoordinateSpace", E("DirectedWaveCoordinateSpace", "LocalToSubWave"));
        Set(config, "columns", 5); Set(config, "rows", 1);
        Set(config, "spawnInterval", 0f);
        Set(config, "enemyPrefab", AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefub/Enemies Prefab/Enemy.prefab").GetComponent(T("Enemy")));
        editor = Editor.CreateEditor(wave);
    }
    [TearDown] public void Cleanup()
    {
        if (editor != null) Object.DestroyImmediate(editor);
        if (root != null) Object.DestroyImmediate(root);
    }
    void Layout(string name, int count = 5)
    {
        Set(config, "formationLayout", E("DirectedWaveFormationLayout", name));
        Set(config, "enemyCount", count);
        if (name == "CustomPoints")
        {
            var points = new Vector3[count];
            for (int i = 0; i < count; i++) points[i] = new Vector3(i - (count - 1) * .5f, i % 2 * .25f, 0);
            Set(config, "customFormationPoints", points);
        }
        Refresh();
    }
    void Bend(float left, float right, float lb = 0, float rb = 0, string falloff = "Smooth", bool enabled = true)
    {
        var settings = Activator.CreateInstance(T("DirectedWaveWingBendSettings"));
        Set(settings, "enabled", enabled); Set(settings, "leftAngle", left); Set(settings, "rightAngle", right);
        Set(settings, "leftInnerBoundary", lb); Set(settings, "rightInnerBoundary", rb);
        Set(settings, "falloff", E("DirectedWaveWingBendFalloff", falloff));
        Set(config, "wingBend", settings); Refresh();
    }
    void Refresh() { Call(wave, "InvalidateBehaviourComponentCache"); Call(wave, "InvalidateSimulationPreviewCache"); if (editor != null) Call(editor, "UpdatePropertySources"); }
    Vector3 Position(int index) => (Vector3)Call(wave, "CalculateFormationPosition", index);
    int Count => (int)Call(wave, "GetSimulationEnemyCount");
    Vector3[] Positions() { var p = new Vector3[Count]; for (int i = 0; i < p.Length; i++) p[i] = Position(i); return p; }

    [TestCase("HorizontalLine", 4)] [TestCase("HorizontalLine", 5)]
    [TestCase("VerticalLine", 4)] [TestCase("VerticalLine", 5)]
    [TestCase("Grid", 4)] [TestCase("Grid", 5)]
    [TestCase("CustomPoints", 4)] [TestCase("CustomPoints", 5)]
    [TestCase("Arc", 4)] [TestCase("Arc", 5)]
    [TestCase("VShape", 4)] [TestCase("VShape", 5)]
    public void ZeroAnglesAndDisabledPreserveLegacyGeometry(string layout, int count)
    {
        Layout(layout, count); var original = Positions();
        Bend(0, 0, .3f, 1f); CollectionAssert.AreEqual(original, Positions());
        Bend(80, -65, .4f, .2f, enabled: false); CollectionAssert.AreEqual(original, Positions());
    }
    [Test] public void WingsAndTheirBoundariesAreIndependent()
    {
        Layout("HorizontalLine", 9); Bend(40, 0); var leftOnly = Positions();
        Bend(40, -25, 0, .6f); var both = Positions();
        for (int i = 0; i <= 4; i++) Near(both[i], leftOnly[i]);
        Bend(0, -25, .8f, .6f); var rightOnly = Positions();
        for (int i = 4; i < 9; i++) Near(both[i], rightOnly[i]);
        Bend(40, -25, .8f, .6f); var alteredLeft = Positions();
        for (int i = 4; i < 9; i++) Near(alteredLeft[i], rightOnly[i]);
        Assert.That(alteredLeft[3].y, Is.EqualTo(0f));
        Assert.That(both[3].y, Is.GreaterThan(0f));
        Assert.That(both[8].y, Is.LessThan(0f));
        Bend(40, -25, 0, .9f); var alteredRight = Positions();
        for (int i = 0; i < 4; i++) Near(alteredRight[i], both[i]);
        Assert.That(alteredRight[7].y, Is.EqualTo(0f));
    }
    [TestCase("HorizontalLine")] [TestCase("Grid")] [TestCase("Arc")] [TestCase("VShape")]
    public void EqualSettingsMirrorExistingSymmetricGeometry(string layout)
    {
        Layout(layout); Bend(35, 35, .2f, .2f);
        var values = Positions();
        foreach (var value in values)
            Assert.That(Array.Exists(values, p => Vector3.Distance(p, new Vector3(-value.x, value.y, value.z)) < .0001f), Is.True);
        if (layout != "Arc") Near(Position(layout == "VShape" ? 0 : 2), Vector3.zero);
    }
    [Test] public void BoundaryEndpointsHaveExactMeaning()
    {
        Layout("HorizontalLine"); Bend(90, 90, 0, 0, "Linear");
        Near(Position(0), new Vector3(0, 2)); Near(Position(1), new Vector3(-Mathf.Sqrt(.5f), Mathf.Sqrt(.5f)));
        Near(Position(4), new Vector3(0, 2)); Near(Position(2), Vector3.zero);
        Bend(90, 90, 1, 1);
        Near(Position(0), new Vector3(0, 2)); Near(Position(1), Vector3.left);
        Near(Position(4), new Vector3(0, 2)); Near(Position(3), Vector3.right);
    }
    [Test] public void NegativeAnglesReverseBendAndFalloffsDiffer()
    {
        Layout("HorizontalLine", 9); Bend(90, 90, 0, 0, "Linear");
        float linear = Mathf.Atan2(Position(5).y, Position(5).x) * Mathf.Rad2Deg;
        Assert.That(linear, Is.EqualTo(22.5f).Within(.001f));
        Bend(90, 90); var positive = Positions();
        Assert.That(Mathf.Atan2(Position(5).y, Position(5).x) * Mathf.Rad2Deg, Is.EqualTo(14.0625f).Within(.001f));
        Bend(-90, -90); var negative = Positions();
        for (int i = 0; i < positive.Length; i++) Near(negative[i], new Vector3(positive[i].x, -positive[i].y, positive[i].z));
    }
    [TestCase("VerticalLine")] [TestCase("Grid")] [TestCase("CustomPoints")]
    public void VerticalAndSingleColumnLayoutsUseY(string layout)
    {
        Layout(layout); Set(config, "columns", 1); Set(config, "rows", 5);
        if (layout == "CustomPoints") Set(config, "customFormationPoints", new[] { Vector3.down * 2, Vector3.up, Vector3.zero, Vector3.down, Vector3.up * 2 });
        Bend(90, 90, 1, 1);
        var points = Positions();
        Assert.That(Array.FindAll(points, p => Vector3.Distance(p, Vector3.left * 2) < .0001f).Length, Is.EqualTo(2));
        Assert.That(Array.Exists(points, p => p == Vector3.zero), Is.True);
    }
    [Test] public void CustomGridUsesCoordinatesNotArrayOrder()
    {
        Layout("CustomPoints");
        Set(config, "customFormationPoints", new[] { Vector3.right * 2, Vector3.left, Vector3.left * 2, Vector3.zero, Vector3.right });
        Bend(90, 0, 1);
        Near(Position(0), Vector3.right * 2); Near(Position(2), Vector3.up * 2); Near(Position(1), Vector3.left);
    }
    [TestCase("HorizontalLine")] [TestCase("VerticalLine")] [TestCase("Grid")]
    [TestCase("CustomPoints")] [TestCase("Arc")] [TestCase("VShape")]
    public void RuntimeScenePreviewAndPreparedPlanMatch(string layout)
    {
        Layout(layout, 6); root.transform.position = new Vector3(7, -4, 0);
        root.transform.rotation = Quaternion.Euler(0, 0, 31); root.transform.localScale = new Vector3(1.3f, .8f, 1);
        Set(config, "formationOffsetStep", new Vector2(.1f, -.07f)); Bend(33, -24, .15f, .7f);
        var runtime = Positions();
        for (int i = 0; i < runtime.Length; i++) Near((Vector3)Call(editor, "GetFormationWorldPosition", i, wave), runtime[i]);
        Call(wave, "PrepareForActivation");
        for (int i = 0; i < runtime.Length; i++) Near((Vector3)Call(wave, "GetSimulationFormationPosition", i), runtime[i]);
        Assert.That(root.transform.eulerAngles.z, Is.EqualTo(31f).Within(.001f));
    }
    [Test] public void SpawnOrderAndIntervalsDoNotChange()
    {
        Layout("HorizontalLine", 8);
        foreach (string mode in Enum.GetNames(T("DirectedWaveSpawnOrderMode")))
        {
            Set(config, "spawnOrderMode", E("DirectedWaveSpawnOrderMode", mode)); Bend(0, 0);
            var before = (int[])Call(wave, "GetSimulationSpawnOrder");
            Bend(140, -170); CollectionAssert.AreEqual(before, (int[])Call(wave, "GetSimulationSpawnOrder"));
            CollectionAssert.AreEqual(before, (int[])Call(editor, "BuildEditorSpawnOrder", wave, Count));
        }
        Assert.That((float)Call(wave, "GetSimulationSpawnInterval"), Is.EqualTo(0));
    }
    [Test] public void LegacyConfigurationReadsNewFieldWithoutMigrationAndSerializesIt()
    {
        Object.DestroyImmediate(editor); editor = null; Object.DestroyImmediate(root);
        root = new GameObject("Legacy Wing Bend"); wave = root.AddComponent(T("DirectedEnemySubWave"));
        using (var so = new SerializedObject(wave))
        {
            so.FindProperty("structuredConfigurationVersion").intValue = 0;
            so.FindProperty("legacyEnemyCount").intValue = 5;
            so.FindProperty("legacySpacing").vector2Value = Vector2.one;
            so.FindProperty("legacyFormationCenter").vector3Value = Vector3.zero;
            so.FindProperty("legacyFormationCoordinateSpace").intValue = 0;
            so.FindProperty("formation.wingBend.enabled").boolValue = true;
            so.FindProperty("formation.wingBend.leftAngle").floatValue = 90;
            so.FindProperty("formation.wingBend.leftInnerBoundary").floatValue = 1;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        Refresh(); Near(Position(0), Vector3.up * 2); Near(Position(4), Vector3.right * 2);
        editor = Editor.CreateEditor(wave); Call(editor, "UpdatePropertySources");
        Near((Vector3)Call(editor, "GetFormationWorldPosition", 0, wave), Position(0));
        var json = JsonUtility.ToJson(wave);
        Assert.That(json, Does.Contain("\"leftAngle\":90"));
        Assert.That((int)Get(wave, "structuredConfigurationVersion"), Is.EqualTo(0));
    }
    [Test] public void FreezeBakesBendWithoutApplyingItTwice()
    {
        Layout("HorizontalLine"); Bend(55, -25); var before = Positions();
        Call(editor, "FreezeFormation"); Refresh();
        Assert.That((bool)Get(Get(config, "wingBend"), "enabled"), Is.False);
        for (int i = 0; i < before.Length; i++) Near(Position(i), before[i]);
        Call(editor, "UnfreezeFormation"); Refresh();
        for (int i = 0; i < before.Length; i++) Near(Position(i), before[i]);
    }
    [Test] public void PreviewFastSeekSnapshotRollbackAndReplayKeepBentPositions()
    {
        Layout("HorizontalLine"); Bend(35, -20);
        var conductor = root.AddComponent(T("Wave"));
        Set(conductor, "SubWavesToCreate", new List<GameObject> { root });
        var player = Activator.CreateInstance(T("WavePreviewPlayer", true), conductor, 5f, new Vector3(0, -3));
        try
        {
            player.GetType().GetProperty("SnapshotInterval").SetValue(player, .25f);
            Seek(player, 3f); var before = Capture(player);
            Assert.That((int)player.GetType().GetProperty("SnapshotCount").GetValue(player), Is.GreaterThan(0));
            Seek(player, 1f);
            Assert.That((int)player.GetType().GetProperty("RestoredSnapshots").GetValue(player), Is.GreaterThan(0));
            Seek(player, 3f); CollectionAssert.AreEqual(before, Capture(player));
            var expected = Positions();
            Assert.That(before.Count, Is.EqualTo(expected.Length));
            for (int i = 0; i < expected.Length; i++) Near(before[i], expected[i]);
        }
        finally { ((IDisposable)player).Dispose(); }
    }
    static void Seek(object player, float time)
    {
        Call(player, "Seek", time);
        for (int guard = 0; (bool)player.GetType().GetProperty("IsSeeking").GetValue(player); guard++)
        { Assert.That(guard, Is.LessThan(200)); Call(player, "Update", 0d, 100d); }
    }
    static Dictionary<int, Vector3> Capture(object player)
    {
        var simulation = player.GetType().GetProperty("Simulation").GetValue(player);
        var session = Call(simulation, "GetSession", 0);
        Assert.That(session, Is.Not.Null);
        var positions = new Dictionary<int, Vector3>(); Call(session, "CopyPreviewPositionsTo", positions); return positions;
    }
}

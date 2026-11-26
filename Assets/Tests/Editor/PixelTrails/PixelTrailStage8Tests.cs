using System;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class PixelTrailStage8Tests
{
    const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    static Type T(string name) => Type.GetType(name + ", Assembly-CSharp", true);
    static object Call(object value, string method, params object[] args) => value.GetType().GetMethod(method, F).Invoke(value, args);
    static void Set(object value, string name, object data) => value.GetType().GetField(name, F).SetValue(value, data);
    static V Field<V>(object value, string name) => (V)value.GetType().GetField(name, F).GetValue(value);
    static V Read<V>(object value, string name) => (V)value.GetType().GetProperty(name).GetValue(value);
    static object Mods(float size = 1, float speed = 1, float life = 1, float width = 1) => Activator.CreateInstance(T("PixelTrailModifiers"), size, speed, life, width);
    ScriptableObject profile;
    GameObject root;
    object Composition => Field<object>(profile, "composition");
    object Settings => Field<object>(Composition, Field<object>(Composition, "effect").ToString().ToLowerInvariant());
    void Setup(string name)
    {
        profile = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Config/PixelTrails/Craft/" + name + ".asset"));
        root = new GameObject("Stage 8 test"); root.SetActive(false);
    }
    object Buffer(object modifiers = null)
    {
        var buffer = Activator.CreateInstance(T("PixelTrailBuffer"), 512);
        Call(buffer, "ConfigureMotionWithModifiers", profile, modifiers ?? Mods()); Call(buffer, "BeginEmission", Vector2.down, Vector2.zero); return buffer;
    }
    void ForceRate()
    {
        string effect = Field<object>(Composition, "effect").ToString();
        Set(profile, "emissionRate", 20f);
        Set(Settings, effect == "Electric" ? "arcFrequency" : effect == "Crystal" ? "fragmentRate" : effect == "Digital" ? "symbolFrequency" : effect == "Glitch" ? "glitchFrequency" : "ghostSpawnRate", Field<float>(profile, "emissionRate"));
    }
    void Emit(object buffer, int count, float born = 0)
    {
        for (uint i = 1; i <= count; i++) Call(buffer, "EmitParticle", Vector2.zero, Vector2.right, 7, born, i);
    }
    Component Renderer()
    {
        var renderer = root.AddComponent(T("PixelTrailRenderer")); Call(renderer, "Initialize", profile); return renderer;
    }
    [TearDown] public void Cleanup()
    {
        if (root != null) UnityEngine.Object.DestroyImmediate(root);
        if (profile != null) UnityEngine.Object.DestroyImmediate(profile);
    }
    [TestCase("Electric")] [TestCase("Crystal")] [TestCase("Digital")] [TestCase("Glitch")] [TestCase("Ghost")]
    public void EachCompositionBuildsVisibleBoundedGeometryUsingOnlyItsPalette(string name)
    {
        Setup(name); ForceRate(); string before = JsonUtility.ToJson(profile);
        var buffer = Buffer(); Emit(buffer, 8); var visuals = Read<object>(buffer, "Visuals");
        Assert.That(Read<int>(visuals, "Count"), Is.EqualTo(8));
        var renderer = Renderer(); Call(renderer, "Draw", buffer, profile, .04f);
        int count = Read<int>(renderer, "VisualQuadCount"); Assert.That(count, Is.GreaterThan(0));
        Assert.That(count, Is.LessThanOrEqualTo(Field<int>(Composition, "maxVisualQuads")));
        var palette = Read<object>(renderer, "RuntimePalette"); var colors = renderer.GetComponent<MeshFilter>().sharedMesh.colors32;
        foreach (var color in colors)
        {
            bool found = false;
            for (int i = 0; i < 16; i++)
            {
                var expected = (Color32)palette.GetType().GetProperty("Item").GetValue(palette, new object[] { i });
                if (color.r == expected.r && color.g == expected.g && color.b == expected.b) { found = true; break; }
            }
            Assert.That(found, Is.True, "Visual RGB must be one of the 16 shared palette entries");
        }
        Assert.That(JsonUtility.ToJson(profile), Is.EqualTo(before));
    }
    [TestCase("Electric")] [TestCase("Crystal")] [TestCase("Digital")] [TestCase("Glitch")] [TestCase("Ghost")]
    public void VisualBirthStorageAndGeometryBudgetsAreSharedAndCannotGrow(string name)
    {
        Setup(name); ForceRate(); Set(Composition, "maxActiveElements", 4); Set(Composition, "maxBirthsPerFrame", 3); Set(Composition, "maxVisualQuads", 32);
        var buffer = Buffer(); var visuals = Read<object>(buffer, "Visuals");
        Emit(buffer, 10); Assert.That(Read<long>(visuals, "TotalBorn"), Is.EqualTo(3)); Assert.That(Read<int>(visuals, "DroppedBirthsLastFrame"), Is.EqualTo(7));
        Call(visuals, "BeginFrame"); Emit(buffer, 10);
        Assert.That(Read<int>(visuals, "Count"), Is.EqualTo(4)); Assert.That(Read<long>(visuals, "EvictedElements"), Is.EqualTo(2));
        var renderer = Renderer(); Call(renderer, "Draw", buffer, profile, .04f);
        Assert.That(Read<int>(renderer, "VisualQuadCount"), Is.InRange(1, 32));
        Call(buffer, "ClearOwner", 7); Assert.That(Read<int>(visuals, "Count"), Is.Zero);
    }
    [TestCase("Electric")] [TestCase("Crystal")] [TestCase("Digital")] [TestCase("Glitch")] [TestCase("Ghost")]
    public void ActualEmitterScalesAllLayerBirthsAndZeroDoesNotSpawn(string name)
    {
        Setup(name); Set(profile, "emissionRate", 120f); ForceRate(); // one visual per primary makes the intensity contract exact
        // The direct sampling fixture intentionally does not run a frame loop; keep the per-frame budget above its 1-second sample count.
        Set(Composition, "maxBirthsPerFrame", 128);
        int? reference = null;
        foreach (int fps in new[] { 30, 60, 120 })
        {
            var go = new GameObject("Sample emitter"); go.SetActive(false); go.transform.SetParent(root.transform);
            var system = go.AddComponent(T("PixelTrailSystem")); Call(system, "SetProfileBeforeInitialization", profile); Call(system, "Awake");
            var emitter = go.AddComponent(T("PixelTrailEmitter")); Set(emitter, "system", system); Set(emitter, "clearOnStop", false); Set(emitter, "intensityMultiplier", .5f);
            Call(emitter, "Sample", 0f);
            for (int frame = 1; frame <= fps; frame++) Call(emitter, "Sample", frame / (float)fps);
            var visuals = Read<object>(Read<object>(system, "Buffer"), "Visuals");
            int births = (int)Read<long>(visuals, "TotalBorn");
            Assert.That(births, Is.EqualTo(10).Within(1)); if (reference.HasValue) Assert.That(births, Is.EqualTo(reference.Value).Within(1)); reference = births;
            Set(emitter, "intensityMultiplier", 0f); Call(emitter, "Sample", 2f);
            Assert.That(Read<long>(visuals, "TotalBorn"), Is.EqualTo(births)); Assert.That(Read<int>(visuals, "Count"), Is.GreaterThan(0));
        }
    }
    [Test] public void LongerLivedGhostLayerRendersAfterCoreExpiresAndKeepsHostGroupAlive()
    {
        Setup("Ghost"); ForceRate(); Set(profile, "lifetime", .1f);
        var host = root.AddComponent(T("PixelTrailHost")); var system = (Component)Call(host, "GetSystem", profile); Call(system, "Awake");
        var buffer = Read<object>(system, "Buffer"); Emit(buffer, 1); Call(buffer, "Expire", .2f, .1f);
        Assert.That(Read<int>(buffer, "Count"), Is.Zero); Assert.That(Read<bool>(buffer, "HasLiveVisuals"), Is.True);
        Call(system.GetComponent(T("PixelTrailRenderer")), "Draw", buffer, profile, .2f);
        Assert.That(system.GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.GreaterThan(0));
        Call(host, "LateUpdate"); Assert.That(Read<int>(host, "SystemCount"), Is.EqualTo(1));
        Call(buffer, "Expire", 2f, .1f); Assert.That(Read<bool>(buffer, "HasLiveVisuals"), Is.False);
    }
    [Test] public void SparseGhostBirthsCarryFractionsIndependentlyForEachEngine()
    {
        Setup("Ghost"); Set(profile, "emissionRate", 120f); Set(Settings, "ghostSpawnRate", 5f);
        var buffer = Buffer(); var visuals = Read<object>(buffer, "Visuals");
        for (int i = 0; i < 12; i++)
            foreach (int owner in new[] { 7, 8 }) Call(buffer, "EmitParticle", Vector2.zero, Vector2.right, owner, 0f, (uint)i);
        Assert.That(Read<long>(visuals, "TotalBorn"), Is.Zero, "engines must not consume each other's fractional credit");
        for (int i = 12; i < 24; i++) Call(buffer, "EmitParticle", Vector2.zero, Vector2.right, 7, 0f, (uint)i);
        Assert.That(Read<long>(visuals, "TotalBorn"), Is.EqualTo(1));
        for (int i = 12; i < 24; i++) Call(buffer, "EmitParticle", Vector2.zero, Vector2.right, 8, 0f, (uint)i);
        Assert.That(Read<long>(visuals, "TotalBorn"), Is.EqualTo(2));
    }
    [Test] public void GlobalModifiersAffectVisualPixelSizeMotionAndOwnLifetime()
    {
        Setup("Ghost"); ForceRate(); Set(profile, "emissionDensity", 0f); Set(Settings, "driftStrength", 0f); Set(Settings, "animationSpeed", 0f); Set(Settings, "dissolveDuration", .05f);
        var buffer = Buffer(Mods(size: 2, speed: 2, life: 2, width: 2)); Emit(buffer, 1); var renderer = Renderer();
        Call(renderer, "Draw", buffer, profile, .1f); var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
        var vertices = mesh.vertices; float unit = Field<float>(profile, "cellSize") * 2 * Field<float>(Settings, "ghostSize");
        Assert.That(vertices[1].x - vertices[0].x, Is.EqualTo(unit).Within(.00001f));
        float y = mesh.bounds.center.y; Call(renderer, "Draw", buffer, profile, .2f);
        Assert.That(mesh.bounds.center.y - y, Is.EqualTo(-Field<float>(profile, "speed") * 2 * .1f).Within(unit));
        Call(buffer, "Expire", 2.2f, 1.6f); Assert.That(Read<bool>(buffer, "HasLiveVisuals"), Is.True);
        Call(buffer, "Expire", 2.5f, 1.6f); Assert.That(Read<bool>(buffer, "HasLiveVisuals"), Is.False);
    }
    [Test] public void BitmapGlyphsAndGhostEyesAreRealHolesAndStylesHaveDistinctMechanics()
    {
        var template = T("PixelTrailVisualTemplates"); var contains = template.GetMethod("Contains");
        Assert.That(contains.Invoke(null, new object[] { 0, 1, 2 }), Is.EqualTo(false), "zero has a hollow center");
        Assert.That(contains.Invoke(null, new object[] { 1, 1, 2 }), Is.EqualTo(true), "one has a center stroke");
        Assert.That(contains.Invoke(null, new object[] { 7, 1, 2 }), Is.EqualTo(false), "ghost eye cutout");
        foreach (string name in new[] { "Electric", "Crystal", "Digital", "Glitch", "Ghost" })
        {
            var asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Config/PixelTrails/Craft/" + name + ".asset");
            Assert.That(Field<object>(Field<object>(asset, "composition"), "effect").ToString(), Is.EqualTo(name));
        }
    }
    [Test] public void AdditionalElementsKeepTheNormalizedSpeedOverLifetimeCurve()
    {
        Setup("Ghost"); ForceRate(); Set(profile, "emissionDensity", 0f);
        Set(profile, "speedOverLifetime", AnimationCurve.Linear(0, 1, 1, 0));
        Set(Settings, "ghostLifetime", 1f); Set(Settings, "driftStrength", 0f); Set(Settings, "animationSpeed", 0f); Set(Settings, "dissolveDuration", .05f);
        var buffer = Buffer(); Emit(buffer, 1); var renderer = Renderer();
        Call(renderer, "Draw", buffer, profile, 0f); var mesh = renderer.GetComponent<MeshFilter>().sharedMesh; float start = mesh.bounds.center.y;
        Call(renderer, "Draw", buffer, profile, .5f);
        Assert.That(mesh.bounds.center.y - start, Is.EqualTo(-Field<float>(profile, "speed") * .375f).Within(Field<float>(profile, "cellSize")));
    }
    [Test] public void InvalidEmptyGlyphSelectionIsReportedAndOldEffectsHaveNoExtraLayers()
    {
        Setup("Digital"); Set(Settings, "glyphSelection", Enum.ToObject(T("PixelTrailGlyphs"), 0));
        Assert.That(Read<bool>(profile, "IsValid"), Is.False);
        foreach (string name in new[] { "Dense", "Expanding", "Breakup", "Vortex" })
        {
            var old = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Config/PixelTrails/Craft/" + name + ".asset");
            Assert.That(Field<object>(Field<object>(old, "composition"), "effect").ToString(), Is.EqualTo("None"));
        }
    }
    [TestCase("electric")] [TestCase("crystal")] [TestCase("digital")] [TestCase("glitch")] [TestCase("ghost")]
    public void NewStyleAndBaseColorRoundTripThroughTheExistingSaveManager(string id)
    {
        string path = System.IO.Path.Combine(Application.dataPath, "../AgentArtifacts/Stage8SaveTests", Guid.NewGuid().ToString("N"));
        var manager = Activator.CreateInstance(T("SaveManager"), path);
        var settings = Activator.CreateInstance(T("ShipTrailSettings")); Set(settings, "styleId", id); Set(settings, "baseColor", Color.magenta);
        Assert.That(Call(manager, "SetHullTrail", "stage8-hull", settings), Is.EqualTo(true));
        var reopened = Activator.CreateInstance(T("SaveManager"), path); var saved = Call(reopened, "ReadHullTrail", "stage8-hull");
        Assert.That(Field<string>(saved, "styleId"), Is.EqualTo(id)); Assert.That(Field<Color>(saved, "baseColor"), Is.EqualTo(Color.magenta));
        Assert.That(Call(reopened, "ReadHullTrail", "other-hull"), Is.Null);
    }
}

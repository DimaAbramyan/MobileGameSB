using System;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class PixelTrailEngineSettingsTests
{
    const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    static Type T(string name) => Type.GetType(name + ", Assembly-CSharp", true);
    static object Call(object value, string method, params object[] args) => value.GetType().GetMethod(method, F).Invoke(value, args);
    static void Set(object value, string field, object data) => value.GetType().GetField(field, F).SetValue(value, data);
    static V Field<V>(object value, string field) => (V)value.GetType().GetField(field, F).GetValue(value);
    static V Read<V>(object value, string property) => (V)value.GetType().GetProperty(property).GetValue(value);
    static object Mods(float size = 1, float speed = 1, float life = 1, float width = 1) => Activator.CreateInstance(T("PixelTrailModifiers"), size, speed, life, width);
    ScriptableObject profile;
    [SetUp] public void Setup()
    {
        profile = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Config/PixelTrails/PixelTrailShipDefault.asset"));
        Set(profile, "emissionRate", 100f); Set(profile, "stationaryEmissionRate", 100f);
        Set(profile, "emissionSpacing", .01f); Set(profile, "cellSize", .01f);
        Set(profile, "maxEmissionsPerFrame", 4096); Set(profile, "lifetime", 2f);
    }
    [TearDown] public void Cleanup() => UnityEngine.Object.DestroyImmediate(profile);
    static int Drain(object scheduler)
    {
        int count = 0; object[] args = { 0f, 0u };
        while ((bool)Call(scheduler, "TryNext", args)) count++;
        return count;
    }
    [TestCase("Time")] [TestCase("Distance")] [TestCase("Hybrid")] [TestCase("Legacy")]
    public void FractionalIntensityIsStableAcrossFrameRates(string mode)
    {
        Set(profile, "emissionMode", Enum.Parse(T("PixelTrailEmissionMode"), mode));
        foreach (float intensity in new[] { .35f, .5f, 1f, 2f })
        foreach (int fps in new[] { 30, 60, 120 })
        {
            var scheduler = Activator.CreateInstance(T("PixelTrailEmissionScheduler")); int count = 0;
            for (int frame = 0; frame < fps * 4; frame++)
            {
                if (mode == "Legacy") Call(scheduler, "PrepareLegacyScaled", 1f / fps, 1f / fps, profile, intensity, 4096);
                else Call(scheduler, "PrepareScaled", 1f / fps, 1f / fps, profile, intensity, true);
                count += Drain(scheduler);
            }
            Assert.That(count, Is.EqualTo(400 * intensity).Within(1), mode + " " + intensity + " at " + fps);
        }
    }
    [Test] public void BaseIntensityAndMountIntensityMultiplyProfileRate()
    {
        Set(profile, "emissionMode", Enum.Parse(T("PixelTrailEmissionMode"), "Time"));
        var scheduler = Activator.CreateInstance(T("PixelTrailEmissionScheduler"));
        Call(scheduler, "PrepareScaled", 0f, 1f, profile, .8f * 1.5f, true);
        Assert.That(Drain(scheduler), Is.EqualTo(120));
        Assert.That(Field<float>(profile, "emissionRate"), Is.EqualTo(100));
    }
    object Buffer(object modifiers)
    {
        var buffer = Activator.CreateInstance(T("PixelTrailBuffer"), 32);
        Call(buffer, "ConfigureMotionWithModifiers", profile, modifiers);
        Call(buffer, "BeginEmission", Vector2.down, Vector2.zero);
        return buffer;
    }
    object Cell(object buffer, int i = 0) => buffer.GetType().GetProperty("Item").GetValue(buffer, new object[] { i });
    void Emit(object buffer) => Call(buffer, "EmitParticle", Vector2.zero, Vector2.right, 1, 0f, 42u);
    [Test] public void ModifiersScaleMotionLifetimeAndWidthWithoutChangingTheProfile()
    {
        Set(profile, "motionMode", Enum.Parse(T("PixelTrailMotionMode"), "Directional")); Set(profile, "speed", 2f);
        Set(profile, "width", 5); Set(profile, "widthMode", Enum.Parse(T("PixelTrailWidthMode"), "OverLifetime"));
        Set(profile, "widthOverLifetime", AnimationCurve.Linear(0, 1, 1, 2));
        string before = JsonUtility.ToJson(profile);
        var original = Buffer(Mods()); var modified = Buffer(Mods(1.5f, 2, 2, 2));
        Emit(original); Emit(modified); Call(original, "UpdateMotion", 1f); Call(modified, "UpdateMotion", 2f);
        Assert.That(Read<float>(modified, "Lifetime"), Is.EqualTo(4));
        Assert.That(Read<float>(modified, "ParticleSizeMultiplier"), Is.EqualTo(1.5f));
        var a = Cell(original); var b = Cell(modified);
        Assert.That(Field<Vector2>(b, "DirectionalVelocity"), Is.EqualTo(new Vector2(0, -4)));
        Assert.That(Field<Vector2>(b, "Position").y, Is.EqualTo(Field<Vector2>(a, "Position").y * 4).Within(.00001f));
        Assert.That(Mathf.Abs(Field<Vector2>(b, "Position").x), Is.GreaterThan(Mathf.Abs(Field<Vector2>(a, "Position").x)));
        Call(modified, "Expire", 2.1f, 4f); Assert.That(Read<int>(modified, "Count"), Is.EqualTo(1));
        Call(modified, "Expire", 4f, 4f); Assert.That(Read<int>(modified, "Count"), Is.Zero);
        Assert.That(JsonUtility.ToJson(profile), Is.EqualTo(before));
    }
    [Test] public void PixelSizeChangesQuadAroundTheSameGridCell()
    {
        Set(profile, "width", 1); var buffer = Buffer(Mods(2)); Emit(buffer);
        var root = new GameObject("Pixel quad test"); root.SetActive(false);
        try
        {
            var renderer = root.AddComponent(T("PixelTrailRenderer")); Call(renderer, "Initialize", profile);
            Call(renderer, "Draw", buffer, profile, 0f); var vertices = root.GetComponent<MeshFilter>().sharedMesh.vertices;
            Assert.That(vertices[1].x - vertices[0].x, Is.EqualTo(.02f).Within(.000001f));
            Assert.That((vertices[0].x + vertices[1].x) * .5f, Is.EqualTo(.005f).Within(.000001f));
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }
    [Test] public void ZeroIntensityKeepsOldParticlesAndDoesNotBlockAnotherSource()
    {
        Set(profile, "emissionMode", Enum.Parse(T("PixelTrailEmissionMode"), "Time"));
        var root = new GameObject("Zero intensity fixture"); root.SetActive(false);
        try
        {
            var host = root.AddComponent(T("PixelTrailHost")); var system = Call(host, "GetSystem", profile); Call(system, "Awake");
            var first = root.AddComponent(T("PixelTrailEmitter")); var point = new GameObject("Second"); point.SetActive(false); point.transform.SetParent(root.transform);
            var second = point.AddComponent(T("PixelTrailEmitter"));
            foreach (var source in new[] { first, second }) { Set(source, "system", system); Set(source, "clearOnStop", false); Call(source, "Sample", 0f); Call(source, "Sample", .1f); }
            var buffer = Read<object>(system, "Buffer"); int count = Read<int>(buffer, "Count"); long births = Read<long>(first, "TotalEmitted");
            Set(first, "intensityMultiplier", 0f); Call(first, "Sample", .3f);
            Assert.That(Read<int>(buffer, "Count"), Is.EqualTo(count)); Assert.That(Read<long>(first, "TotalEmitted"), Is.EqualTo(births));
            Call(second, "Sample", .3f); Assert.That(Read<int>(buffer, "Count"), Is.GreaterThan(count));
            Set(first, "intensityMultiplier", .5f); first.transform.position = Vector3.right * 1.5f;
            Call(first, "Sample", 5f); Assert.That(Read<long>(first, "TotalEmitted"), Is.EqualTo(births));
            Call(first, "Sample", 5.1f); Assert.That(Read<long>(first, "TotalEmitted") - births, Is.InRange(4L, 6L));
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }
    [Test] public void GeometrySplitsSystemsButSharesMaterialAndIntensityDoesNotSplit()
    {
        var root = new GameObject("Host modifier fixture"); root.SetActive(false);
        try
        {
            var host = root.AddComponent(T("PixelTrailHost"));
            var a = (Component)Call(host, "GetSystemWithModifiers", profile, (Color?)Color.cyan, Mods());
            var b = (Component)Call(host, "GetSystemWithModifiers", profile, (Color?)Color.cyan, Mods(life: 2));
            Assert.That(Call(host, "GetSystemWithModifiers", profile, (Color?)Color.cyan, Mods()), Is.SameAs(a));
            Assert.That(b, Is.Not.SameAs(a)); Assert.That(Read<int>(host, "SystemCount"), Is.EqualTo(2));
            Assert.That(a.GetComponent<MeshRenderer>().sharedMaterial, Is.SameAs(b.GetComponent<MeshRenderer>().sharedMaterial));
            Assert.That(Read<float>(a, "EffectiveLifetime"), Is.EqualTo(2)); Assert.That(Read<float>(b, "EffectiveLifetime"), Is.EqualTo(4));
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }
    [Test] public void DirectionOverrideIsLocalEvenForWorldSpaceProfiles()
    {
        Set(profile, "directionSpace", Enum.Parse(T("PixelTrailDirectionSpace"), "World")); Set(profile, "direction", Vector2.down);
        var method = T("PixelTrailEmitter").GetMethod("ResolveDirection"); var rotation = Quaternion.Euler(0, 0, 90);
        Assert.That((Vector2)method.Invoke(null, new object[] { profile, rotation, false, Vector2.down }), Is.EqualTo(Vector2.down));
        Vector2 direction = (Vector2)method.Invoke(null, new object[] { profile, rotation, true, Vector2.down });
        Assert.That(Vector2.Distance(direction, Vector2.right), Is.LessThan(.00001f));
    }
    [Test] public void ExistingPrefabsGetIdentityDefaultsAndPlayerSaveContainsNoEngineConfiguration()
    {
        foreach (var path in new[] { "Assets/Prefub/Ships/Arkanoid.prefab", "Assets/GameContent/Hulls/Gameplay/BlackHoleCraft.prefab", "Assets/GameContent/Hulls/Gameplay/OrbitCraft.prefab" })
        {
            var controller = AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent(T("ShipPixelTrailController"));
            var settings = Read<object>(controller, "GlobalTrailSettings"); Assert.That(Read<object>(settings, "Modifiers"), Is.EqualTo(Mods()));
            Assert.That(Field<float>(settings, "baseIntensity"), Is.EqualTo(1));
            foreach (var mount in Read<Array>(controller, "Mounts")) Assert.That(Field<float>(mount, "intensityMultiplier"), Is.EqualTo(1));
        }
        var fields = T("ShipTrailSettings").GetFields(BindingFlags.Public | BindingFlags.Instance);
        Assert.That(Array.ConvertAll(fields, f => f.Name), Is.EquivalentTo(new[] { "styleId", "baseColor" }));
    }
}

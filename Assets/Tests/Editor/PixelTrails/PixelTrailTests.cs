using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class PixelTrailTests
{
    private static Type BufferType => Type.GetType("PixelTrailBuffer, Assembly-CSharp", true);
    private static object Buffer(int size = 1500) => Activator.CreateInstance(BufferType, size);
    private static object Call(object o, string method, params object[] args) => o.GetType().GetMethod(method).Invoke(o, args);
    private static int Count(object o) => (int)BufferType.GetProperty("Count").GetValue(o);
    private static Vector2Int Grid(object o, int index)
    {
        object cell = BufferType.GetProperty("Item").GetValue(o, new object[] { index });
        return (Vector2Int)cell.GetType().GetField("Grid").GetValue(cell);
    }

    [Test]
    public void WorldGridUsesFloorAcrossOrigin()
    {
        Assert.That(BufferType.GetMethod("ToGrid").Invoke(null, new object[] { new Vector2(-0.001f, 0.07f), .035f }),
            Is.EqualTo(new Vector2Int(-1, 2)));
    }

    [TestCase(40, 0)] [TestCase(0, -40)] [TestCase(-40, 23)] [TestCase(40, 40)]
    public void FastSegmentsHaveNoMissingMajorAxisSteps(int x, int y)
    {
        var b = Buffer();
        Call(b, "Segment", Vector2Int.zero, new Vector2Int(x, y), 1, 0f, .1f, 1, true);
        int steps = Mathf.Max(Mathf.Abs(x), Mathf.Abs(y));
        Assert.That(Count(b), Is.EqualTo(steps + 1));
        for (int i = 1; i < Count(b); i++)
        {
            Vector2Int delta = Grid(b, i) - Grid(b, i - 1);
            Assert.That(Mathf.Max(Mathf.Abs(delta.x), Mathf.Abs(delta.y)), Is.EqualTo(1));
        }
        Assert.That(Grid(b, Count(b) - 1), Is.EqualTo(new Vector2Int(x, y)));
    }

    [Test]
    public void WidthRefreshAndExpiryArePerCellAndOwner()
    {
        var b = Buffer();
        Call(b, "Segment", Vector2Int.zero, Vector2Int.zero, 1, 0f, 0f, 5, true);
        Assert.That(Count(b), Is.EqualTo(5));
        Call(b, "Stamp", Vector2Int.zero, 1, .3f);
        Call(b, "Stamp", Vector2Int.zero, 2, .4f);
        Call(b, "Expire", .61f, .6f);
        Assert.That(Count(b), Is.EqualTo(2));
        Call(b, "ClearOwner", 1);
        Assert.That(Count(b), Is.EqualTo(1));
        Call(b, "Expire", 1.01f, .6f);
        Assert.That(Count(b), Is.Zero);
    }

    [Test]
    public void CapacityAndSwapRemovalKeepIndexConsistent()
    {
        var b = Buffer(3);
        for (int i = 0; i < 20; i++) Call(b, "Stamp", new Vector2Int(i, 0), 1, (float)i);
        Assert.That(Count(b), Is.EqualTo(3));
        Call(b, "Stamp", new Vector2Int(19, 0), 1, 21f);
        Assert.That(Count(b), Is.EqualTo(3));
        Call(b, "Clear");
        Call(b, "Stamp", Vector2Int.zero, 1, 0f);
        Assert.That(Count(b), Is.EqualTo(1));
    }

    [Test]
    public void PaletteHasExactly16DiscreteAgeSteps()
    {
        var type = Type.GetType("PixelTrailProfile, Assembly-CSharp", true);
        var p = ScriptableObject.CreateInstance(type);
        try
        {
            var palette = (Color[])type.GetField("palette").GetValue(p);
            Assert.That(palette.Length, Is.EqualTo(16));
            type.GetField("lifetime").SetValue(p, 1f);
            for (int i = 0; i < 16; i++)
                Assert.That(Call(p, "Evaluate", (i + .5f) / 16f), Is.EqualTo((Color32)palette[i]));
        }
        finally { UnityEngine.Object.DestroyImmediate(p); }
    }

    [Test]
    public void EmitterTeleportDisableAndWorldAnchoring()
    {
        var profileType = Type.GetType("PixelTrailProfile, Assembly-CSharp", true);
        var systemType = Type.GetType("PixelTrailSystem, Assembly-CSharp", true);
        var emitterType = Type.GetType("PixelTrailEmitter, Assembly-CSharp", true);
        var rendererType = Type.GetType("PixelTrailRenderer, Assembly-CSharp", true);
        var profile = ScriptableObject.CreateInstance(profileType);
        var material = new Material(Shader.Find("Game/Pixel Trail"));
        var root = new GameObject("Trail test");
        root.SetActive(false);
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        try
        {
            profileType.GetField("material").SetValue(profile, material);
            var system = root.AddComponent(systemType);
            systemType.GetField("profile", flags).SetValue(system, profile);
            systemType.GetMethod("Awake", flags).Invoke(system, null);
            var nozzle = new GameObject("Nozzle");
            nozzle.transform.SetParent(root.transform, false);
            var emitter = nozzle.AddComponent(emitterType);
            emitterType.GetField("system").SetValue(emitter, system);
            emitterType.GetMethod("Awake", flags).Invoke(emitter, null);
            var sample = emitterType.GetMethod("Sample", flags);
            sample.Invoke(emitter, new object[] { 0f });
            nozzle.transform.position = new Vector3(0, .35f);
            sample.Invoke(emitter, new object[] { .1f });
            object buffer = systemType.GetProperty("Buffer").GetValue(system);
            int beforeJump = Count(buffer);
            Assert.That(beforeJump, Is.GreaterThan(20));
            nozzle.transform.position = new Vector3(0, 10);
            sample.Invoke(emitter, new object[] { .2f });
            Assert.That(Count(buffer), Is.EqualTo(beforeJump + 3), "Teleport must stamp only its destination.");
            var renderer = root.GetComponent(rendererType);
            Call(renderer, "Draw", buffer, profile, .2f);
            var mesh = root.GetComponent<MeshFilter>().sharedMesh;
            Vector3 worldBefore = root.transform.TransformPoint(mesh.vertices[0]);
            root.transform.position = new Vector3(3, 4);
            Call(renderer, "Draw", buffer, profile, .2f);
            Assert.That(Vector3.Distance(worldBefore, root.transform.TransformPoint(mesh.vertices[0])), Is.LessThan(.00001f));
            emitterType.GetMethod("OnDisable", flags).Invoke(emitter, null);
            Assert.That(Count(buffer), Is.Zero);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
            UnityEngine.Object.DestroyImmediate(profile);
            UnityEngine.Object.DestroyImmediate(material);
        }
    }
}

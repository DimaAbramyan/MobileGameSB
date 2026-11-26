using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class PixelTrailStage3Tests
{
    static Type T(string n) => Type.GetType(n + ", Assembly-CSharp", true);
    static object Call(object o, string m, params object[] a) => o.GetType().GetMethod(m).Invoke(o, a);
    static void Set(object o, string f, object v) => o.GetType().GetField(f).SetValue(o, v);
    static void Mode(object p, string f, string type, string value) => Set(p, f, Enum.Parse(T(type), value));
    static object Cell(object b, int i) => b.GetType().GetProperty("Item").GetValue(b, new object[] { i });
    static V Field<V>(object o, string f) => (V)o.GetType().GetField(f).GetValue(o);
    static int Count(object b) => (int)b.GetType().GetProperty("Count").GetValue(b);
    ScriptableObject profile;
    [SetUp] public void Setup()
    {
        profile = ScriptableObject.CreateInstance(T("PixelTrailProfile"));
        Set(profile, "lifetime", 10f);
        Set(profile, "emissionRate", 10f);
        Set(profile, "emissionSpacing", .1f);
    }
    [TearDown] public void Cleanup() => UnityEngine.Object.DestroyImmediate(profile);
    object Scheduler(string mode)
    {
        Mode(profile, "emissionMode", "PixelTrailEmissionMode", mode);
        return Activator.CreateInstance(T("PixelTrailEmissionScheduler"));
    }
    List<float> Step(object s, float distance, float dt)
    {
        Call(s, "Prepare", distance, dt, profile);
        var result = new List<float>();
        object[] args = { 0f, 0u };
        while ((bool)Call(s, "TryNext", args)) result.Add((float)args[0]);
        return result;
    }
    object Buffer()
    {
        var b = Activator.CreateInstance(T("PixelTrailBuffer"), 1500);
        Call(b, "ConfigureMotion", profile);
        Call(b, "BeginEmission", Vector2.down, Vector2.zero);
        return b;
    }
    void Emit(object b, uint seed, float born = 0, int owner = 1) => Call(b, "EmitParticle", Vector2.zero, Vector2.right, owner, born, seed);

    [Test] public void DistanceCarriesRemainderAndDoesNotDuplicateBoundary()
    {
        var s = Scheduler("Distance");
        Assert.That(Step(s, .06f, .1f), Is.Empty);
        var births = Step(s, .06f, .1f);
        Assert.That(births.Count, Is.EqualTo(1));
        Assert.That(births[0], Is.EqualTo(2f / 3f).Within(.00001f));
        Assert.That(Step(s, .08f, .1f).Count, Is.EqualTo(1));
        Assert.That(Step(s, 0, .1f), Is.Empty);
    }
    [Test] public void TimeCarriesRemainderAndInterpolatesBirth()
    {
        var s = Scheduler("Time");
        Assert.That(Step(s, 0, .06f), Is.Empty);
        var births = Step(s, 0, .06f);
        Assert.That(births.Count, Is.EqualTo(1));
        Assert.That(births[0], Is.EqualTo(2f / 3f).Within(.00001f));
        Assert.That(Step(s, 0, .08f).Count, Is.EqualTo(1));
    }
    [Test] public void DisablingStationaryEmissionPreservesTravelledDistance()
    {
        Set(profile, "stationaryEmission", false);
        var s = Scheduler("Distance");
        Assert.That(Step(s, .06f, .1f), Is.Empty);
        Assert.That(Step(s, 0, 2f), Is.Empty);
        Assert.That(Step(s, .04f, .1f).Count, Is.EqualTo(1));
    }
    [Test] public void HybridUsesCompetingThresholdsNotTheirSum()
    {
        var s = Scheduler("Hybrid");
        Assert.That(Step(s, 1, 1).Count, Is.EqualTo(10));
        Assert.That(Step(s, 0, 1).Count, Is.EqualTo(10));
        Assert.That(Step(s, 2, 1).Count, Is.EqualTo(20));
    }
    [TestCase("Distance")] [TestCase("Time")] [TestCase("Hybrid")]
    public void CountsAndBirthsMatchAt30_60_120Fps(string mode)
    {
        Set(profile, "emissionRate", 90f);
        Set(profile, "emissionSpacing", .025f);
        List<float> reference = null;
        foreach (int fps in new[] { 30, 60, 120 })
        {
            var s = Scheduler(mode);
            var births = new List<float>();
            for (int frame = 0; frame < fps * 2; frame++)
                foreach (float f in Step(s, 2f / fps, 1f / fps)) births.Add((frame + f) / fps);
            if (reference == null) reference = births;
            Assert.That(births.Count, Is.EqualTo(reference.Count).Within(1));
            for (int i = 0; i < Mathf.Min(births.Count, reference.Count); i++)
                Assert.That(births[i], Is.EqualTo(reference[i]).Within(.00001f));
        }
    }
    [Test] public void ResetDropsPauseAndTeleportDebtAndBudgetCannotCatchUpLater()
    {
        var s = Scheduler("Time");
        Step(s, 0, .09f); Call(s, "Reset");
        Assert.That(Step(s, 0, .02f), Is.Empty);
        Set(profile, "maxEmissionsPerFrame", 8);
        Assert.That(Step(s, 0, 100f).Count, Is.EqualTo(8));
        Assert.That(Step(s, 0, .01f), Is.Empty);
        Set(profile, "stationaryEmission", false);
        Assert.That(Step(s, 0, 100f), Is.Empty);
    }
    [Test] public void WidthChangesPositionNotPixelSizeAndIsFixedToBirthAxis()
    {
        Mode(profile, "widthMode", "PixelTrailWidthMode", "OverLifetime");
        Set(profile, "widthOverLifetime", AnimationCurve.Linear(0, 1f / 3f, 1, 3f));
        Set(profile, "lifetime", 2f);
        var b = Buffer(); Emit(b, 3);
        var first = Field<Vector2>(Cell(b, 0), "Position");
        Call(b, "BeginEmission", Vector2.left, Vector2.up);
        Call(b, "UpdateMotion", 1f);
        var later = Field<Vector2>(Cell(b, 0), "Position");
        Assert.That(Mathf.Abs(later.x - first.x), Is.GreaterThan(.005f));
        Assert.That(later.y, Is.EqualTo(first.y).Within(.00001f));
        var root = new GameObject("Width pixel size");
        var mat = new Material(Shader.Find("Game/Pixel Trail"));
        try
        {
            Set(profile, "material", mat);
            var renderer = root.AddComponent(T("PixelTrailRenderer"));
            Call(renderer, "Initialize", profile); Call(renderer, "Draw", b, profile, 1f);
            var vertices = root.GetComponent<MeshFilter>().sharedMesh.vertices;
            Assert.That(Vector3.Distance(vertices[0], vertices[1]), Is.EqualTo(.035f).Within(.00001f));
        }
        finally { UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(mat); }
    }
    [Test] public void WidthDistributionsFavorCentreOrEdges()
    {
        double[] means = new double[3];
        string[] modes = { "Uniform", "CenterWeighted", "EdgeWeighted" };
        for (int m = 0; m < 3; m++)
            for (int i = 0; i < 1000; i++)
                means[m] += Math.Abs((float)T("PixelTrailBuffer").GetMethod("DistributionOffset").Invoke(null,
                    new object[] { Enum.Parse(T("PixelTrailWidthDistribution"), modes[m]), (i + .5f) / 1000f }));
        Assert.That(means[1], Is.LessThan(means[0]));
        Assert.That(means[2], Is.GreaterThan(means[0]));
    }
    [Test] public void DensityIsStableReversibleAndDoesNotDeleteLogicalParticles()
    {
        Mode(profile, "densityMode", "PixelTrailDensityMode", "OverLifetime");
        Set(profile, "densityOverLifetime", AnimationCurve.Linear(0, 1, 1, 0));
        var b = Buffer();
        for (uint i = 1; i <= 100; i++) Emit(b, i);
        var mask = new bool[100]; int initial = 0, middle = 0, last = 0;
        for (int i = 0; i < 100; i++)
        {
            initial += (bool)Call(b, "IsVisible", i, 0f) ? 1 : 0;
            mask[i] = (bool)Call(b, "IsVisible", i, 5f); middle += mask[i] ? 1 : 0;
            last += (bool)Call(b, "IsVisible", i, 10f) ? 1 : 0;
        }
        Assert.That(initial, Is.EqualTo(100)); Assert.That(middle, Is.InRange(25, 75)); Assert.That(last, Is.Zero);
        Assert.That(Count(b), Is.EqualTo(100));
        for (int i = 0; i < 100; i++) Assert.That(Call(b, "IsVisible", i, 5f), Is.EqualTo(mask[i]));
        // Evaluating an earlier/higher-density age restores visibility without respawning.
        Assert.That(Call(b, "IsVisible", 0, 0f), Is.True);
    }
    [Test] public void MultipleOwnersAndHiddenOverlapKeepVisibleQuad()
    {
        Set(profile, "width", 1);
        Set(profile, "emissionDensity", .5f);
        var b = Buffer();
        for (uint i = 1; i <= 100; i++) Emit(b, i, i * .001f, (int)(i % 2));
        var root = new GameObject("Density overlap"); var mat = new Material(Shader.Find("Game/Pixel Trail"));
        try
        {
            Set(profile, "material", mat);
            var renderer = root.AddComponent(T("PixelTrailRenderer")); Call(renderer, "Initialize", profile);
            Call(renderer, "Draw", b, profile, .2f);
            Assert.That(root.GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.EqualTo(4));
            Call(b, "ClearOwner", 0); Assert.That(Count(b), Is.EqualTo(50));
            Call(renderer, "Draw", b, profile, .2f);
            Assert.That(root.GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.EqualTo(4));
        }
        finally { UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(mat); }
    }
    [Test] public void IncreasingDensityRestoresParticlesDuringTheirLifetime()
    {
        Mode(profile, "densityMode", "PixelTrailDensityMode", "OverLifetime");
        Set(profile, "densityOverLifetime", new AnimationCurve(new Keyframe(0, 1), new Keyframe(.4f, 0),
            new Keyframe(.8f, 1), new Keyframe(1, 1)));
        var b = Buffer();
        for (uint i = 1; i <= 20; i++) Emit(b, i);
        Call(b, "UpdateMotion", 4f);
        for (int i = 0; i < 20; i++) Assert.That(Call(b, "IsVisible", i, 4f), Is.False);
        Call(b, "UpdateMotion", 8f);
        for (int i = 0; i < 20; i++) Assert.That(Call(b, "IsVisible", i, 8f), Is.True);
        Assert.That(Count(b), Is.EqualTo(20));
    }
    [Test] public void NewSettingsDefaultToLegacyAndSeedsReproduceDistribution()
    {
        Assert.That(profile.GetType().GetField("emissionMode").GetValue(profile).ToString(), Is.EqualTo("Legacy"));
        var a = Buffer(); var b = Buffer();
        for (uint i = 0; i < 50; i++) { Emit(a, i); Emit(b, i); }
        for (int i = 0; i < 50; i++)
        {
            Assert.That(Field<Vector2>(Cell(a, i), "Position"), Is.EqualTo(Field<Vector2>(Cell(b, i), "Position")));
            Assert.That(Field<float>(Cell(a, i), "DensityThreshold"), Is.EqualTo(Field<float>(Cell(b, i), "DensityThreshold")));
        }
    }
}

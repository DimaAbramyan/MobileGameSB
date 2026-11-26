using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class PixelTrailMotionTests
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static Type T(string name) => Type.GetType(name + ", Assembly-CSharp", true);
    static object Call(object target, string method, params object[] args) => target.GetType().GetMethod(method).Invoke(target, args);
    static void Set(object target, string field, object value) => target.GetType().GetField(field).SetValue(target, value);
    static V Field<V>(object target, string field) => (V)target.GetType().GetField(field).GetValue(target);
    static object Cell(object buffer, int i) => buffer.GetType().GetProperty("Item").GetValue(buffer, new object[] { i });
    static int Count(object buffer) => (int)buffer.GetType().GetProperty("Count").GetValue(buffer);
    ScriptableObject profile;
    object buffer;

    [SetUp] public void Setup()
    {
        profile = ScriptableObject.CreateInstance(T("PixelTrailProfile"));
        Set(profile, "lifetime", 2f);
        buffer = Activator.CreateInstance(T("PixelTrailBuffer"), 1500);
    }
    [TearDown] public void Cleanup() => UnityEngine.Object.DestroyImmediate(profile);
    void Mode(string mode)
    {
        Set(profile, "motionMode", Enum.Parse(T("PixelTrailMotionMode"), mode));
        Call(buffer, "ConfigureMotion", profile);
        Call(buffer, "BeginEmission", Vector2.right, new Vector2(2, 3));
    }
    void Stamp(float born = 0) => Call(buffer, "Stamp", Vector2Int.zero, 1, born);
    Vector2 Position(int i = 0) => Field<Vector2>(Cell(buffer, i), "Position");
    void Near(Vector2 actual, Vector2 expected) => Assert.That(Vector2.Distance(actual, expected), Is.LessThan(.00001f));

    [Test] public void StaticRefreshesAndNeverMoves()
    {
        Mode("Static"); Stamp(); Stamp(.1f);
        Call(buffer, "UpdateMotion", 1f);
        Assert.That(Count(buffer), Is.EqualTo(1));
        Assert.That(Field<Vector2Int>(Cell(buffer, 0), "Grid"), Is.EqualTo(Vector2Int.zero));
    }
    [Test] public void DirectionalCurveIntegratesOverAge()
    {
        Set(profile, "speed", 2f);
        Set(profile, "speedOverLifetime", AnimationCurve.Linear(0, 1, 1, 0));
        Mode("Directional"); Stamp();
        Vector2 origin = Position();
        Call(buffer, "UpdateMotion", 1f);
        Near(Position(), origin + Vector2.right * 1.5f);
    }
    [Test] public void InheritanceIsSignedAndCapturedAtBirth()
    {
        Set(profile, "inheritVelocityFactor", -.5f);
        Mode("VelocityInheritance"); Stamp();
        Vector2 origin = Position();
        Call(buffer, "BeginEmission", Vector2.down, Vector2.zero);
        Call(buffer, "UpdateMotion", 1f);
        Near(Position(), origin + new Vector2(-1, -1.5f));
    }
    [Test] public void DriftIsRepeatableAndDoesNotTouchUnityRandom()
    {
        Mode("RandomDrift");
        var state = UnityEngine.Random.state;
        Stamp(); Vector2 velocity = Field<Vector2>(Cell(buffer, 0), "Velocity");
        Assert.That(UnityEngine.Random.state, Is.EqualTo(state));
        var other = Activator.CreateInstance(T("PixelTrailBuffer"), 1500);
        Call(other, "ConfigureMotion", profile);
        Call(other, "Stamp", Vector2Int.zero, 123, 0f);
        Near(Field<Vector2>(Cell(other, 0), "Velocity"), velocity);
        Assert.That(velocity.magnitude, Is.InRange(.05f, .20001f));
    }
    [Test] public void TurbulenceIsContinuousAndIndependentOfUpdateCount()
    {
        Mode("Turbulence"); Stamp();
        Call(buffer, "UpdateMotion", .5f); Vector2 before = Position();
        Call(buffer, "UpdateMotion", .501f);
        Assert.That(Vector2.Distance(Position(), before), Is.LessThan(.0003f));
        Call(buffer, "UpdateMotion", 1f); Vector2 oneStep = Position();
        for (int i = 0; i <= 100; i++) Call(buffer, "UpdateMotion", i * .01f);
        Near(Position(), oneStep);
    }
    [Test] public void SlowMotionRetainsFractionsAndOnlyDisplayIsQuantized()
    {
        Set(profile, "speed", .01f);
        Mode("Directional"); Stamp();
        Vector2 origin = Position();
        for (int i = 0; i <= 100; i++) Call(buffer, "UpdateMotion", i * .01f);
        Near(Position(), origin + Vector2.right * .01f);
        Vector2Int expected = new Vector2Int(Mathf.FloorToInt(Position().x / .035f), Mathf.FloorToInt(Position().y / .035f));
        Assert.That(Field<Vector2Int>(Cell(buffer, 0), "Grid"), Is.EqualTo(expected));
    }
    [Test] public void OverlapKeepsParticlesButUsesOneQuad()
    {
        Mode("Directional"); Stamp(); Stamp();
        Assert.That(Count(buffer), Is.EqualTo(2));
        var root = new GameObject("Overlap test");
        var material = new Material(Shader.Find("Game/Pixel Trail"));
        try
        {
            Set(profile, "material", material);
            var renderer = root.AddComponent(T("PixelTrailRenderer"));
            Call(renderer, "Initialize", profile);
            Call(renderer, "Draw", buffer, profile, 0f);
            Assert.That(root.GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.EqualTo(4));
        }
        finally { UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(material); }
    }
    [Test] public void SaturationAndOwnerRemovalMaintainBoundedQueue()
    {
        Mode("RandomDrift");
        for (int i = 0; i < 5000; i++) Call(buffer, "Stamp", new Vector2Int(i, 0), i % 4, i * .001f);
        Assert.That(Count(buffer), Is.EqualTo(1500));
        Call(buffer, "ClearOwner", 2);
        for (int i = 0; i < 2000; i++) Stamp(i);
        Assert.That(Count(buffer), Is.EqualTo(1500));
        Call(buffer, "Expire", 3000f, 2f);
        Assert.That(Count(buffer), Is.Zero);
        Stamp(); Assert.That(Count(buffer), Is.EqualTo(1));
    }
    [Test] public void LocalDirectionAndSegmentVelocitySurviveRotationAndTeleport()
    {
        Set(profile, "material", new Material(Shader.Find("Game/Pixel Trail")));
        Set(profile, "motionMode", Enum.Parse(T("PixelTrailMotionMode"), "Directional, VelocityInheritance"));
        Set(profile, "direction", Vector2.right);
        var root = new GameObject("Emitter context test"); root.SetActive(false);
        try
        {
            var system = root.AddComponent(T("PixelTrailSystem"));
            T("PixelTrailSystem").GetField("profile", Private).SetValue(system, profile);
            T("PixelTrailSystem").GetMethod("Awake", Private).Invoke(system, null);
            var emitter = root.AddComponent(T("PixelTrailEmitter"));
            Set(emitter, "system", system);
            T("PixelTrailEmitter").GetMethod("Awake", Private).Invoke(emitter, null);
            var sample = T("PixelTrailEmitter").GetMethod("Sample", Private);
            sample.Invoke(emitter, new object[] { 0f });
            root.transform.position = Vector3.up;
            sample.Invoke(emitter, new object[] { 1f });
            object b = T("PixelTrailSystem").GetProperty("Buffer").GetValue(system);
            Near(Field<Vector2>(Cell(b, Count(b) - 1), "Velocity"), Vector2.up);
            root.transform.rotation = Quaternion.Euler(0, 0, 90);
            root.transform.position = new Vector3(100, 100);
            sample.Invoke(emitter, new object[] { 2f });
            Near(Field<Vector2>(Cell(b, 0), "DirectionalVelocity"), Vector2.right);
            Near(Field<Vector2>(Cell(b, Count(b) - 1), "DirectionalVelocity"), Vector2.up);
            Near(Field<Vector2>(Cell(b, Count(b) - 1), "Velocity"), Vector2.zero);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
            UnityEngine.Object.DestroyImmediate(Field<Material>(profile, "material"));
        }
    }
}

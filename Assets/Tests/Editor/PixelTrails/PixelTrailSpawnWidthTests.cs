using System;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class PixelTrailSpawnWidthTests
{
    const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static Type T(string n) => Type.GetType(n + ", Assembly-CSharp", true);
    static object Call(object o, string m, params object[] a) => o.GetType().GetMethod(m, F).Invoke(o, a);
    static void Set(object o, string f, object v) => o.GetType().GetField(f, F).SetValue(o, v);
    static V Field<V>(object o, string f) => (V)o.GetType().GetField(f, F).GetValue(o);
    static V Read<V>(object o, string p) => (V)o.GetType().GetProperty(p).GetValue(o);
    ScriptableObject profile; GameObject root;
    [SetUp] public void Setup()
    {
        profile = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Config/PixelTrails/Craft/Breakup.asset"));
        root = new GameObject("Spawn area fixture"); root.SetActive(false);
    }
    [TearDown] public void Cleanup() { UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(profile); }
    object Buffer(float width, Vector2 direction, float hullWidth = 1)
    {
        Set(profile, "overrideEmissionSpawnWidth", true); Set(profile, "emissionSpawnWidth", width);
        var b = Activator.CreateInstance(T("PixelTrailBuffer"), 2048);
        var modifiers = Activator.CreateInstance(T("PixelTrailModifiers"), 1f, 1f, 1f, hullWidth);
        Call(b, "ConfigureMotionWithModifiers", profile, modifiers); Call(b, "BeginEmission", direction, Vector2.zero); return b;
    }
    object Cell(object b, int i) => b.GetType().GetProperty("Item").GetValue(b, new object[] { i });
    void Emit(object b, Vector2 center, int count) { for (uint i = 0; i < count; i++) Call(b, "EmitParticle", center, Vector2.right, 1, 0f, i); }
    [TestCase(0f)] [TestCase(37f)] [TestCase(90f)] [TestCase(180f)]
    public void BirthSpanIsUniformAndPerpendicularToActualEmissionDirection(float angle)
    {
        Vector2 direction = Quaternion.Euler(0,0,angle) * Vector2.down; Vector2 side = Vector2.Perpendicular(direction);
        var b = Buffer(.2f, direction, 1.5f); Vector2 center = new Vector2(1.25f,-2); Emit(b, center, 1024);
        int[] bins = new int[8]; float min = 1, max = -1;
        for (int i = 0; i < 1024; i++)
        {
            Vector2 offset = Field<Vector2>(Cell(b,i), "InitialPosition") - center;
            Assert.That(Mathf.Abs(Vector2.Dot(offset,direction)), Is.LessThan(.00001f));
            float lateral = Vector2.Dot(offset, side); Assert.That(lateral, Is.InRange(-.15001f,.15001f));
            min = Mathf.Min(min,lateral); max = Mathf.Max(max,lateral);
            bins[Mathf.Clamp((int)((lateral+.15f)/.3f*8),0,7)]++;
            Assert.That(Field<Vector2Int>(Cell(b,i), "Grid"), Is.EqualTo((Vector2Int)T("PixelTrailBuffer").GetMethod("ToGrid").Invoke(null,new object[]{Field<Vector2>(Cell(b,i),"InitialPosition"),Field<float>(profile,"cellSize")})));
        }
        Assert.That(min, Is.LessThan(-.14f)); Assert.That(max, Is.GreaterThan(.14f));
        foreach (int bin in bins) Assert.That(bin, Is.InRange(80,180), "Births must not cluster at the center or form a fixed band sequence");
    }
    [Test] public void ZeroOverrideEmitsExactlyAtCenterDespiteLifetimeWidth()
    {
        var b = Buffer(0, Vector2.down); var center = new Vector2(.4f,-.7f); Emit(b,center,64);
        for(int i=0;i<64;i++) Assert.That(Field<Vector2>(Cell(b,i),"InitialPosition"), Is.EqualTo(center));
    }
    [Test] public void DisabledOverridePreservesTheExistingProfileWidthPath()
    {
        Set(profile,"overrideEmissionSpawnWidth",false); var b=Activator.CreateInstance(T("PixelTrailBuffer"),128);
        Call(b,"ConfigureMotion",profile); Call(b,"BeginEmission",Vector2.down,Vector2.zero); Emit(b,Vector2.zero,32);
        float half=(Field<int>(profile,"width")-1)*.5f*Field<float>(profile,"cellSize");
        for(int i=0;i<32;i++) Assert.That(Vector2.Distance(Field<Vector2>(Cell(b,i),"InitialPosition"),Field<Vector2>(Cell(b,i),"WidthAxis")*half), Is.LessThan(.000001f));
    }
    [Test] public void BirthWidthDoesNotChangeMotionRelativeToBirthOrBreakupVelocities()
    {
        Set(profile,"motionMode",Enum.Parse(T("PixelTrailMotionMode"),"Directional"));
        var a=Buffer(0,Vector2.down); var b=Buffer(.2f,Vector2.down); Emit(a,Vector2.zero,32); Emit(b,Vector2.zero,32);
        Call(a,"UpdateMotion",.3f); Call(b,"UpdateMotion",.3f);
        for(int i=0;i<32;i++)
        {
            var x=Cell(a,i);var y=Cell(b,i);
            Assert.That(Field<Vector2>(x,"DirectionalVelocity"),Is.EqualTo(Field<Vector2>(y,"DirectionalVelocity")));
            Assert.That(Field<Vector2>(x,"BreakupVelocity"),Is.EqualTo(Field<Vector2>(y,"BreakupVelocity")));
            Vector2 da=Field<Vector2>(x,"Position")-Field<Vector2>(x,"InitialPosition"), db=Field<Vector2>(y,"Position")-Field<Vector2>(y,"InitialPosition");
            Assert.That(Vector2.Distance(da,db),Is.LessThan(.00001f));
        }
    }
    [Test] public void ActualEmitterBirthRateIsIndependentOfSpawnWidth()
    {
        Set(profile,"emissionRate",100f);
        foreach(float width in new[]{0f,.2f})
        {
            Set(profile,"overrideEmissionSpawnWidth",true);Set(profile,"emissionSpawnWidth",width);
            var go=new GameObject("Emitter "+width);go.SetActive(false);go.transform.SetParent(root.transform);
            var system=go.AddComponent(T("PixelTrailSystem"));Call(system,"SetProfileBeforeInitialization",profile);Call(system,"Awake");
            var emitter=go.AddComponent(T("PixelTrailEmitter"));Set(emitter,"system",system);Call(emitter,"Sample",0f);
            for(int i=1;i<=60;i++)Call(emitter,"Sample",i/60f);
            Assert.That(Read<long>(emitter,"TotalEmitted"),Is.EqualTo(100).Within(1));
        }
    }
    [Test] public void Stage8ProfilesKeepTheCompatibleSpawnMode()
    {
        foreach(string name in new[]{"Electric","Crystal","Digital","Glitch","Ghost"})
        {
            var p=AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Config/PixelTrails/Craft/"+name+".asset");
            Assert.That(Field<bool>(p,"overrideEmissionSpawnWidth"),Is.False,name);
        }
    }
}

using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEditor;

public sealed class PixelTrailStage4Tests
{
    static Type T(string n)=>Type.GetType(n+", Assembly-CSharp",true);
    static object Call(object o,string m,params object[] a)=>o.GetType().GetMethod(m).Invoke(o,a);
    static void Set(object o,string f,object v)=>o.GetType().GetField(f).SetValue(o,v);
    static V F<V>(object o,string f)=>(V)o.GetType().GetField(f).GetValue(o);
    static object Cell(object b,int i)=>b.GetType().GetProperty("Item").GetValue(b,new object[]{i});
    static int Count(object b)=>(int)b.GetType().GetProperty("Count").GetValue(b);
    static void Mode(object p,string f,string type,string value)=>Set(p,f,Enum.Parse(T(type),value));
    ScriptableObject p;
    [SetUp] public void Setup(){p=ScriptableObject.CreateInstance(T("PixelTrailProfile"));Set(p,"lifetime",1f);Set(p,"width",1);}
    [TearDown] public void Cleanup()=>UnityEngine.Object.DestroyImmediate(p);
    object Buffer(ScriptableObject profile=null,int capacity=1500)
    {var b=Activator.CreateInstance(T("PixelTrailBuffer"),capacity);Call(b,"ConfigureMotion",profile??p);Call(b,"BeginEmission",Vector2.down,Vector2.zero);return b;}
    void Emit(object b,uint id=1,float born=0,Vector2? position=null)=>Call(b,"EmitParticle",position??Vector2.zero,Vector2.right,1,born,id);
    Vector2 Position(object b,int i=0)=>F<Vector2>(Cell(b,i),"Position");
    void Breakup(){Set(p,"breakupEnabled",true);Set(p,"breakupStart",.4f);Set(p,"breakupDuration",.2f);Set(p,"breakupEdgeBias",0f);Set(p,"breakupSpeedMin",1f);Set(p,"breakupSpeedMax",1f);}
    bool Visible(object b,int i,float time)=>(bool)Call(b,"IsVisible",i,time);
    void Fade(string mode){Mode(p,"fadeMode","PixelTrailFadeMode",mode);Set(p,"fadeStart",0f);Set(p,"fadeEnd",1f);}
    [Test] public void OldProfilesKeepAllNewEffectsDisabledAndLegacyPalette()
    {
        foreach(string name in new[]{"PixelTrailDefault","PixelTrailMotionDemo","PixelTrailDense","PixelTrailExpanding","PixelTrailSparse"})
        {
            var old=AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Config/PixelTrails/"+name+".asset");Assert.That(old,Is.Not.Null);
            Assert.That(F<bool>(old,"breakupEnabled")||F<bool>(old,"spatialNoiseEnabled"),Is.False);
            Assert.That(F<object>(old,"fadeMode").ToString(),Is.EqualTo("Legacy"));Assert.That(F<object>(old,"colorMode").ToString(),Is.EqualTo("Legacy"));
            for(int i=0;i<16;i++)Assert.That((Color32)Call(old,"Evaluate",(i+.1f)/16*F<float>(old,"lifetime")),Is.EqualTo((Color32)F<Color[]>(old,"palette")[i]));
        }
    }
    [Test] public void DisabledEffectsIgnoreTheirSettingsExactly()
    {
        Mode(p,"motionMode","PixelTrailMotionMode","Directional, VelocityInheritance, RandomDrift, Turbulence");
        var other=UnityEngine.Object.Instantiate(p);
        try
        {
            Set(other,"breakupStrength",99f);Set(other,"breakupSeed",7);Set(other,"noiseStrength",99f);Set(other,"ditherSeed",9);
            var a=Buffer();var b=Buffer(other);
            for(uint i=1;i<=50;i++){Emit(a,i);Emit(b,i);}
            Call(a,"UpdateMotion",.7f);Call(b,"UpdateMotion",.7f);
            for(int i=0;i<50;i++){Assert.That(Position(a,i),Is.EqualTo(Position(b,i)));Assert.That(Visible(a,i,.7f),Is.EqualTo(Visible(b,i,.7f)));}
        }
        finally{UnityEngine.Object.DestroyImmediate(other);}
    }
    [Test] public void BreakupStartsWithoutPositionOrVelocityJump()
    {
        Breakup();var b=Buffer();Emit(b);var origin=Position(b);
        Call(b,"UpdateMotion",.399f);Assert.That(Position(b),Is.EqualTo(origin));
        Call(b,"UpdateMotion",.4f);Assert.That(Position(b),Is.EqualTo(origin));
        Call(b,"UpdateMotion",.4001f);Assert.That(Vector2.Distance(Position(b),origin),Is.LessThan(1e-7f));
        Call(b,"UpdateMotion",.6f);Assert.That(Vector2.Distance(Position(b),origin),Is.EqualTo(.1f).Within(1e-5));
        Call(b,"UpdateMotion",.8f);Assert.That(Vector2.Distance(Position(b),origin),Is.EqualTo(.3f).Within(1e-5));
    }
    [Test] public void EdgeBiasUsesBirthTransverseCoordinateAndRotationCannotSteerOldParticles()
    {
        Breakup();Set(p,"width",7);Set(p,"breakupStart",.6f);Set(p,"breakupEdgeBias",.8f);var b=Buffer();
        int edge=-1,core=-1;
        for(uint id=1;id<=300;id++)
        {
            Emit(b,id);var cell=Cell(b,(int)id-1);float u=F<Vector2>(cell,"WidthAxis").magnitude;
            if(u>.9f)edge=(int)id-1;if(u<.03f)core=(int)id-1;
        }
        Assert.That(edge>=0&&core>=0,Is.True);
        Assert.That(F<float>(Cell(b,edge),"BreakupStartAge"),Is.LessThan(F<float>(Cell(b,core),"BreakupStartAge")));
        Vector2 velocity=F<Vector2>(Cell(b,edge),"BreakupVelocity");Assert.That(Vector2.Dot(velocity,F<Vector2>(Cell(b,edge),"WidthAxis")),Is.GreaterThan(0));
        Call(b,"BeginEmission",Vector2.left,Vector2.one);Call(b,"UpdateMotion",.4f);
        Assert.That(F<Vector2>(Cell(b,edge),"BreakupVelocity"),Is.EqualTo(velocity));
        Assert.That(Vector2.Distance(Position(b,edge),F<Vector2>(Cell(b,edge),"InitialPosition")),Is.GreaterThan(.05f));
        Assert.That(Position(b,core),Is.EqualTo(F<Vector2>(Cell(b,core),"InitialPosition")));
    }
    [Test] public void BreakupCombinesWithEveryPriorMotionFlagAndSeedsReplayAcrossUpdateCounts()
    {
        Breakup();Mode(p,"breakupDirection","PixelTrailBreakupDirection","Random");Mode(p,"motionMode","PixelTrailMotionMode","Directional, VelocityInheritance, RandomDrift, Turbulence");Set(p,"spatialNoiseEnabled",true);
        var a=Buffer();var b=Buffer();var random=UnityEngine.Random.state;
        for(uint id=1;id<=30;id++){Emit(a,id,.1f);Emit(b,id,.1f);}
        Assert.That(UnityEngine.Random.state,Is.EqualTo(random));
        Call(a,"UpdateMotion",.9f);for(int i=0;i<=90;i++)Call(b,"UpdateMotion",i*.01f);
        for(int i=0;i<30;i++)Assert.That(Position(a,i),Is.EqualTo(Position(b,i)));
        Set(p,"breakupSeed",42);var c=Buffer();Emit(c,1,.1f);Call(c,"UpdateMotion",.9f);
        Assert.That(Position(c),Is.Not.EqualTo(Position(a)));
    }
    [Test] public void SpatialFieldIsCoherentForNeighborsAndSharedAcrossBirthAges()
    {
        Set(p,"spatialNoiseEnabled",true);Set(p,"noiseStrength",1f);var b=Buffer();
        Emit(b,1,0,Vector2.zero);Emit(b,99,0,new Vector2(.001f,0));
        Call(b,"UpdateMotion",.5f);
        Assert.That(Vector2.Distance(Position(b,0),Position(b,1)-new Vector2(.001f,0)),Is.LessThan(.004f));
        var later=Buffer();Emit(later,6,.2f);Call(later,"UpdateMotion",.5f);var atHalf=Position(later);
        Call(later,"UpdateMotion",.501f);Vector2 lateDelta=Position(later)-atHalf;
        var earlier=Position(b);Call(b,"UpdateMotion",.501f);
        Assert.That(Vector2.Distance(Position(b)-earlier,lateDelta),Is.LessThan(.00001f));
    }
    [TestCase(false,4)] [TestCase(true,8)]
    public void BayerRanksTileStablyInNegativeAndPositiveWorldCells(bool eight,int size)
    {
        var method=T("PixelTrailDither").GetMethod("BayerThreshold");var ranks=new HashSet<float>();
        for(int x=0;x<size;x++)for(int y=0;y<size;y++)
        {
            float rank=(float)method.Invoke(null,new object[]{new Vector2Int(x,y),eight});ranks.Add(rank);
            Assert.That(rank,Is.InRange(0f,1f));Assert.That(method.Invoke(null,new object[]{new Vector2Int(x-size,y-size),eight}),Is.EqualTo(rank));
        }
        Assert.That(ranks.Count,Is.EqualTo(size*size));
        Assert.That(method.Invoke(null,new object[]{new Vector2Int(1,0),false}),Is.EqualTo(8.5f/16));
    }
    [TestCase("RandomDither")] [TestCase("Bayer4x4")] [TestCase("Bayer8x8")]
    public void DensityThenDitherIsStableAndFullyHidesAtEnd(string mode)
    {
        Fade(mode);Set(p,"emissionDensity",.6f);var b=Buffer();
        for(uint id=1;id<=128;id++)Emit(b,id,0,new Vector2(id*.035f,0));
        for(int i=0;i<128;i++)
        {
            float threshold=mode=="RandomDither"?F<float>(Cell(b,i),"DitherThreshold")
                :(float)T("PixelTrailDither").GetMethod("BayerThreshold").Invoke(null,new object[]{F<Vector2Int>(Cell(b,i),"Grid"),mode=="Bayer8x8"});
            bool expected=F<float>(Cell(b,i),"DensityThreshold")<.6f&&threshold<.5f;
            for(int repeat=0;repeat<4;repeat++)Assert.That(Visible(b,i,.5f),Is.EqualTo(expected));
            Assert.That(Visible(b,i,1f),Is.False);
        }
        Assert.That(Count(b),Is.EqualTo(128));
    }
    [Test] public void HiddenYoungerParticleCannotChooseColorAndAllDitherQuadsAreOpaque()
    {
        Fade("RandomDither");var search=Buffer();uint low=0,high=0;
        for(uint id=1;id<100;id++){Emit(search,id);float t=F<float>(Cell(search,(int)id-1),"DitherThreshold");if(t<.2f)low=id;if(t>.8f)high=id;}
        Assert.That(low!=0&&high!=0,Is.True);var b=Buffer();Emit(b,low);Emit(b,high,.2f);
        var root=new GameObject("Stage4 dither overlap");var material=new Material(Shader.Find("Game/Pixel Trail"));
        try
        {
            Set(p,"material",material);var renderer=root.AddComponent(T("PixelTrailRenderer"));Call(renderer,"Initialize",p);Call(renderer,"Draw",b,p,.7f);
            var mesh=root.GetComponent<MeshFilter>().sharedMesh;Assert.That(mesh.vertexCount,Is.EqualTo(4));
            Color32 expected=(Color32)Call(p,"Evaluate",.7f);expected.a=255;
            foreach(var color in mesh.colors32)Assert.That(color,Is.EqualTo(expected));
        }
        finally{UnityEngine.Object.DestroyImmediate(root);UnityEngine.Object.DestroyImmediate(material);}
    }
    [Test] public void CachedIndexCurveClampsAndNeverInterpolatesRgb()
    {
        Mode(p,"colorMode","PixelTrailColorMode","PaletteIndexCurve");Fade("Bayer4x4");Set(p,"fadeStart",1f);
        Set(p,"paletteIndexOverLifetime",new AnimationCurve(new Keyframe(0,-10),new Keyframe(.25f,7),new Keyframe(.5f,2),new Keyframe(.75f,35),new Keyframe(1,0)));
        var palette=F<Color[]>(p,"palette");var colors=new HashSet<Color32>();
        for(int i=0;i<16;i++){palette[i]=new Color(i/15f,(15-i)/15f,.25f,.3f);Color32 c=palette[i];c.a=255;colors.Add(c);}
        var b=Buffer();Emit(b);var root=new GameObject("Curve palette");var material=new Material(Shader.Find("Game/Pixel Trail"));
        try
        {
            Set(p,"material",material);var renderer=root.AddComponent(T("PixelTrailRenderer"));Call(renderer,"Initialize",p);
            for(int i=0;i<64;i++){Call(renderer,"Draw",b,p,i/64f);foreach(var color in root.GetComponent<MeshFilter>().sharedMesh.colors32)Assert.That(colors.Contains(color),Is.True);}
            Assert.That(Call(p,"Evaluate",0f),Is.EqualTo((Color32)palette[0]));Assert.That(Call(p,"Evaluate",.75f),Is.EqualTo((Color32)palette[15]));
        }
        finally{UnityEngine.Object.DestroyImmediate(root);UnityEngine.Object.DestroyImmediate(material);}
    }
    [Test] public void AllEffectsRemainBoundedGridAlignedAndAllocateNoManagedMemoryInUpdate()
    {
        Breakup();Set(p,"spatialNoiseEnabled",true);Fade("Bayer8x8");var b=Buffer();
        for(uint id=1;id<=5000;id++)Emit(b,id);
        Assert.That(Count(b),Is.EqualTo(1500));
        var update=(Action<float>)Delegate.CreateDelegate(typeof(Action<float>),b,b.GetType().GetMethod("UpdateMotion"));
        var visible=(Func<int,float,bool>)Delegate.CreateDelegate(typeof(Func<int,float,bool>),b,b.GetType().GetMethod("IsVisible"));
        for(int i=0;i<20;i++){update(.7f);for(int j=0;j<1500;j++)visible(j,.7f);}
        long before=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<20;i++){update(.7f);for(int j=0;j<1500;j++)visible(j,.7f);}
        long bytes=GC.GetAllocatedBytesForCurrentThread()-before;Assert.That(bytes,Is.Zero);
        for(int i=0;i<1500;i++)Assert.That(F<Vector2Int>(Cell(b,i),"Grid"),Is.EqualTo(Call(b,"ToGrid",Position(b,i),.035f)));
        Call(b,"Expire",1f,1f);Assert.That(Count(b),Is.Zero);
    }
}

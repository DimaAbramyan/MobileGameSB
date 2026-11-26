using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public sealed class PixelTrailPaletteTests
{
    static Type T(string n)=>Type.GetType(n+", Assembly-CSharp",true);
    static object Create(ScriptableObject p,Color? c=null)=>T("PixelTrailPalette").GetMethod("Create").Invoke(null,new object[]{p,c});
    static Color32 At(object p,int i)=>(Color32)p.GetType().GetProperty("Item").GetValue(p,new object[]{i});
    sealed class CollisionComparer:IEqualityComparer<object> { public new bool Equals(object a,object b)=>a.Equals(b);public int GetHashCode(object o)=>1; }
    [Test] public void GeneratedCurveUsesDiscreteCachedIndicesAndOpaqueDither()
    {
        var p=ScriptableObject.CreateInstance(T("PixelTrailProfile"));var root=new GameObject("Generated curve fixture");var mat=new Material(Shader.Find("Game/Pixel Trail"));
        void Set(string field,object value)=>p.GetType().GetField(field).SetValue(p,value);
        try
        {
            Set("material",mat);Set("paletteMode",Enum.Parse(T("PixelTrailPaletteMode"),"Generated"));Set("baseColor",new Color(.2f,.3f,1,.25f));Set("lifetime",1f);
            Set("colorMode",Enum.Parse(T("PixelTrailColorMode"),"PaletteIndexCurve"));Set("fadeMode",Enum.Parse(T("PixelTrailFadeMode"),"Bayer8x8"));Set("fadeStart",1f);
            float[] times={0,.125f,.25f,.5f,.75f,.875f};int[] indices={0,3,7,12,5,15};var keys=new Keyframe[6];for(int i=0;i<6;i++)keys[i]=new Keyframe(times[i],indices[i]);Set("paletteIndexOverLifetime",new AnimationCurve(keys));
            var renderer=root.AddComponent(T("PixelTrailRenderer"));renderer.GetType().GetMethod("Initialize").Invoke(renderer,new object[]{p});
            var buffer=Activator.CreateInstance(T("PixelTrailBuffer"),new object[]{1500});buffer.GetType().GetMethod("ConfigureMotion").Invoke(buffer,new object[]{p});buffer.GetType().GetMethod("Stamp").Invoke(buffer,new object[]{Vector2Int.zero,1,0f});
            var palette=renderer.GetType().GetProperty("RuntimePalette").GetValue(renderer);
            for(int i=0;i<times.Length;i++){renderer.GetType().GetMethod("Draw").Invoke(renderer,new[]{buffer,p,(object)times[i]});var actual=root.GetComponent<MeshFilter>().sharedMesh.colors32[0];var expected=At(palette,indices[i]);expected.a=255;Assert.That(actual,Is.EqualTo(expected));}
        }
        finally{UnityEngine.Object.DestroyImmediate(root);UnityEngine.Object.DestroyImmediate(p);UnityEngine.Object.DestroyImmediate(mat);}
    }
    [Test] public void PresetCopiesAllSixteenRgbaWithoutTouchingProfile()
    {
        var p=ScriptableObject.CreateInstance(T("PixelTrailProfile"));
        try{var colors=(Color[])p.GetType().GetField("palette").GetValue(p);string before=JsonUtility.ToJson(p);var palette=Create(p,Color.red);
            for(int i=0;i<16;i++)Assert.That(At(palette,i),Is.EqualTo((Color32)colors[i]));
            Assert.That(JsonUtility.ToJson(p),Is.EqualTo(before));}
        finally{UnityEngine.Object.DestroyImmediate(p);}
    }
    [Test] public void GeneratedPrimariesNeutralsAlphaAndDeterminism()
    {
        var p=ScriptableObject.CreateInstance(T("PixelTrailProfile"));
        try{p.GetType().GetField("paletteMode").SetValue(p,Enum.Parse(T("PixelTrailPaletteMode"),"Generated"));string before=JsonUtility.ToJson(p);
            foreach(var color in new[]{Color.red,Color.green,Color.blue,Color.white,Color.black,Color.gray,new Color(1,.188f,.188f,.35f)})
            {var a=Create(p,color);Assert.That(a,Is.EqualTo(Create(p,color)));Assert.That(a.GetType().GetProperty("Count").GetValue(a),Is.EqualTo(16));
                Assert.That(At(a,7),Is.EqualTo((Color32)color));
                for(int i=0;i<16;i++){var c=At(a,i);Assert.That(c.a,Is.EqualTo(((Color32)color).a));if(color==Color.white||color==Color.gray||color==Color.black)Assert.That(c.r==c.g&&c.g==c.b,Is.True);}}
            Assert.That(JsonUtility.ToJson(p),Is.EqualTo(before));
            var red=Create(p,Color.red);var blue=Create(p,Color.blue);var dictionary=new Dictionary<object,int>(new CollisionComparer()){{red,1},{blue,2}};
            Assert.That(dictionary.Count,Is.EqualTo(2));Assert.That(dictionary[Create(p,Color.red)],Is.EqualTo(1));
            Assert.That(Create(p,new Color(1,0,0,.5f)),Is.Not.EqualTo(red));}
        finally{UnityEngine.Object.DestroyImmediate(p);}
    }
}

#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

public sealed partial class PixelTrailPlayModeTests
{
    [UnityTest] public IEnumerator Stage4FreezesMotionColorAndDitherAndKeepsResidualParticles()
    {
        var root=new GameObject("Stage4 lifecycle");root.SetActive(false);
        var rig=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Config/PixelTrails/PixelTrailRig.prefab"),root.transform);
        var st=Type.GetType("PixelTrailSystem, Assembly-CSharp",true);var et=Type.GetType("PixelTrailEmitter, Assembly-CSharp",true);
        var system=rig.GetComponent(st);var emitter=rig.GetComponentInChildren(et);
        var field=st.GetField("profile",BindingFlags.Instance|BindingFlags.NonPublic);
        var profile=UnityEngine.Object.Instantiate((ScriptableObject)field.GetValue(system));var pt=profile.GetType();
        void Set(string name,object value)=>pt.GetField(name).SetValue(profile,value);
        void Mode(string name,string type,string value)=>Set(name,Enum.Parse(Type.GetType(type+", Assembly-CSharp",true),value));
        Set("lifetime",1f);Set("maxActiveCells",80);Set("breakupEnabled",true);Set("breakupStart",.05f);
        Set("breakupSpeedMin",.5f);Set("breakupSpeedMax",1f);Set("spatialNoiseEnabled",true);
        Mode("emissionMode","PixelTrailEmissionMode","Time");Set("emissionRate",600f);
        Mode("fadeMode","PixelTrailFadeMode","Bayer8x8");Set("fadeStart",.3f);
        Mode("colorMode","PixelTrailColorMode","PaletteIndexCurve");
        field.SetValue(system,profile);et.GetField("clearOnStop").SetValue(emitter,false);
        float scale=Time.timeScale;
        try
        {
            root.SetActive(true);yield return new WaitForSeconds(.2f);
            var b=st.GetProperty("Buffer").GetValue(system);int Count()=>(int)b.GetType().GetProperty("Count").GetValue(b);
            Vector2 Position(){var c=b.GetType().GetProperty("Item").GetValue(b,new object[]{0});return (Vector2)c.GetType().GetField("Position").GetValue(c);}
            Assert.That(Count(),Is.InRange(1,80));((Behaviour)emitter).enabled=false;
            var before=Position();yield return new WaitForSeconds(.15f);Assert.That(Vector2.Distance(before,Position()),Is.GreaterThan(.001f));
            Time.timeScale=0;yield return null;int pausedCount=Count();Vector2 paused=Position();
            var mesh=rig.GetComponent<MeshFilter>().sharedMesh;var vertices=mesh.vertices;var colors=mesh.colors32;
            yield return new WaitForSecondsRealtime(.15f);
            Assert.That(Count(),Is.EqualTo(pausedCount));Assert.That(Position(),Is.EqualTo(paused));
            CollectionAssert.AreEqual(vertices,mesh.vertices);CollectionAssert.AreEqual(colors,mesh.colors32);
            Time.timeScale=scale;yield return new WaitForSeconds(1.05f);
            Assert.That(Count(),Is.Zero);Assert.That(mesh.vertexCount,Is.Zero);
        }
        finally{Time.timeScale=scale;UnityEngine.Object.Destroy(root);UnityEngine.Object.Destroy(profile);}
    }
}
#endif

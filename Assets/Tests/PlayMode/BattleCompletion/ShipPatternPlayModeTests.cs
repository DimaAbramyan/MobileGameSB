#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class ShipPatternPlayModeTests
{
    const BindingFlags F=BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
    static Type T(string name)=>Type.GetType(name+", Assembly-CSharp",true);
    static object Call(object target,string method,params object[] args)=>target.GetType().GetMethod(method,F).Invoke(target,args);
    static object Settings(string id)=>JsonUtility.FromJson("{\"patternId\":\""+id+"\",\"color\":{\"r\":0,\"g\":1,\"b\":0,\"a\":1}}",T("ShipPatternSettings"));
    [UnityTest] public IEnumerator NewWeaponReparentRotationAndReenableKeepOwnerPattern()
    {
        var first=new GameObject("first",typeof(SpriteRenderer));var second=new GameObject("second",typeof(SpriteRenderer));
        try
        {
            var factory=T("ShipColorMaterialApplier").GetMethod("ForShip");
            var material=AssetDatabase.LoadAssetAtPath<Material>("Assets/Render/New Material.mat");first.GetComponent<SpriteRenderer>().sharedMaterial=material;second.GetComponent<SpriteRenderer>().sharedMaterial=material;
            var a=factory.Invoke(null,new object[]{first});var b=factory.Invoke(null,new object[]{second});
            var catalog=AssetDatabase.LoadAssetAtPath("Assets/Config/ShipPatterns/ShipPatternCatalog.asset",T("ShipPatternCatalog"));
            Call(a,"ApplyPattern",catalog,Settings("stripes"));Call(b,"ApplyPattern",catalog,Settings("circuit"));
            var gun=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefub/Weapons/MiniGun.prefab"),first.transform);
            foreach(var component in gun.GetComponents<Behaviour>())if(T("Weapon").IsInstanceOfType(component))component.enabled=false;
            var renderer=gun.GetComponent<SpriteRenderer>();var block=new MaterialPropertyBlock();renderer.GetPropertyBlock(block);
            var stripeMask=block.GetTexture("_PatternTex");Assert.That(block.GetFloat("_PatternEnabled"),Is.EqualTo(1));Assert.That(block.GetVector("_PatternTransform").y,Is.EqualTo(6.5f));
            gun.transform.localRotation=Quaternion.Euler(0,0,45);yield return null;
            renderer.GetPropertyBlock(block);Assert.That(block.GetTexture("_PatternTex"),Is.SameAs(stripeMask));Assert.That(block.GetVector("_PatternTransform").y,Is.EqualTo(6.5f));
            gun.transform.SetParent(second.transform);renderer.GetPropertyBlock(block);Assert.That(block.GetTexture("_PatternTex"),Is.Not.SameAs(stripeMask));
            second.SetActive(false);yield return null;second.SetActive(true);renderer.GetPropertyBlock(block);Assert.That(block.GetFloat("_PatternEnabled"),Is.EqualTo(1));Assert.That(block.GetColor("_PatternColor"),Is.EqualTo(Color.green));
            Call(b,"ApplyPattern",catalog,Settings("none"));renderer.GetPropertyBlock(block);Assert.That(block.GetFloat("_PatternEnabled"),Is.Zero);
            Assert.That(renderer.sharedMaterial,Is.SameAs(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefub/Weapons/MiniGun.prefab").GetComponent<SpriteRenderer>().sharedMaterial));
        }
        finally{UnityEngine.Object.Destroy(first);UnityEngine.Object.Destroy(second);}
    }
}
#endif

#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class ShipSurfacePlayModeTests
{
    const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static Type T(string name) => Type.GetType(name + ", Assembly-CSharp", true);
    static object Call(object target, string name, params object[] args) => target.GetType().GetMethod(name, F).Invoke(target,args);
    static object Settings(string id, Color color)
    {
        var settings=Activator.CreateInstance(T("ShipSurfaceSettings"));T("ShipSurfaceSettings").GetField("materialId").SetValue(settings,id);T("ShipSurfaceSettings").GetField("effectColor").SetValue(settings,color);return settings;
    }
    [UnityTest] public IEnumerator SwitchingShipsAndReenablingKeepTheirOwnSurfaces()
    {
        var first=new GameObject("first",typeof(SpriteRenderer));var second=new GameObject("second",typeof(SpriteRenderer));
        try
        {
            var material=AssetDatabase.LoadAssetAtPath<Material>("Assets/Render/New Material.mat");
            first.GetComponent<SpriteRenderer>().sharedMaterial=material;second.GetComponent<SpriteRenderer>().sharedMaterial=material;
            var factory=T("ShipColorMaterialApplier").GetMethod("ForShip",BindingFlags.Static|BindingFlags.Public);
            var a=factory.Invoke(null,new object[]{first});var b=factory.Invoke(null,new object[]{second});
            var catalog=AssetDatabase.LoadAssetAtPath("Assets/Config/ShipSurfaces/ShipSurfaceCatalog.asset",T("ShipSurfaceCatalog"));
            Call(a,"ApplySurface",catalog,Settings("holographic",Color.magenta));Call(b,"ApplySurface",catalog,Settings("emissive",Color.green));
            var weaponPrefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefub/Weapons/MiniGun.prefab");
            var weapon=UnityEngine.Object.Instantiate(weaponPrefab,first.transform);
            foreach(var behaviour in weapon.GetComponents<Behaviour>())
                if(T("Weapon").IsInstanceOfType(behaviour))behaviour.enabled=false;
            var weaponBlock=new MaterialPropertyBlock();weapon.GetComponent<SpriteRenderer>().GetPropertyBlock(weaponBlock);
            Assert.That(weaponBlock.GetFloat("_SurfaceMode"),Is.EqualTo(4),"Weapon installed after material selection");
            Assert.That(weaponBlock.GetColor("_SurfaceEffectColor"),Is.EqualTo(Color.magenta));
            Assert.That(weaponBlock.GetFloat("_SurfaceYOffset")*weapon.GetComponent<SpriteRenderer>().sprite.rect.height,Is.EqualTo(6).Within(.0001f));
            weapon.transform.SetParent(second.transform);
            weapon.GetComponent<SpriteRenderer>().GetPropertyBlock(weaponBlock);
            Assert.That(weaponBlock.GetFloat("_SurfaceMode"),Is.EqualTo(5),"Weapon switched to another ship");
            Assert.That(weaponBlock.GetColor("_SurfaceEffectColor"),Is.EqualTo(Color.green));
            first.SetActive(false);yield return null;first.SetActive(true);second.SetActive(false);yield return null;second.SetActive(true);
            var block=new MaterialPropertyBlock();first.GetComponent<SpriteRenderer>().GetPropertyBlock(block);
            Assert.That(block.GetFloat("_SurfaceMode"),Is.EqualTo(4));Assert.That(block.GetColor("_SurfaceEffectColor"),Is.EqualTo(Color.magenta));
            second.GetComponent<SpriteRenderer>().GetPropertyBlock(block);Assert.That(block.GetFloat("_SurfaceMode"),Is.EqualTo(5));Assert.That(block.GetColor("_SurfaceEffectColor"),Is.EqualTo(Color.green));
            Assert.That(first.GetComponent<SpriteRenderer>().sharedMaterial,Is.SameAs(second.GetComponent<SpriteRenderer>().sharedMaterial));
            weapon.GetComponent<SpriteRenderer>().GetPropertyBlock(weaponBlock);
            Assert.That(weaponBlock.GetFloat("_SurfaceMode"),Is.EqualTo(5),"Reenabled weapon inherits owner");
            Call(b,"ApplySurface",catalog,Settings("matte",Color.green));
            weapon.GetComponent<SpriteRenderer>().GetPropertyBlock(weaponBlock);
            Assert.That(weaponBlock.GetFloat("_SurfaceMode"),Is.Zero,"Returning to Matte clears weapon effect");
        }
        finally{UnityEngine.Object.Destroy(first);UnityEngine.Object.Destroy(second);}
    }
}
#endif

using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class ShipSurfaceTests
{
    const BindingFlags F = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static Type T(string name) => Type.GetType(name + ", Assembly-CSharp", true);
    static object Call(object value, string method, params object[] args) => value.GetType().GetMethod(method, F).Invoke(value, args);
    static object Get(object value, string name) => value.GetType().GetField(name).GetValue(value);
    static void Set(object value, string name, object field) => value.GetType().GetField(name).SetValue(value, field);
    static object Catalog() => AssetDatabase.LoadAssetAtPath("Assets/Config/ShipSurfaces/ShipSurfaceCatalog.asset", T("ShipSurfaceCatalog"));
    static object Settings(string id) { var value = Activator.CreateInstance(T("ShipSurfaceSettings")); Set(value,"materialId",id);Set(value,"effectColor",Color.magenta); return value; }

    [Test] public void CatalogProvidesSixDistinctEffectsAndBothShadersExposeBindings()
    {
        var catalog=Catalog();var materials=(Array)Get(catalog,"materials");Assert.That(materials.Length,Is.EqualTo(6));
        for(int i=0;i<materials.Length;i++)Assert.That((int)Get(materials.GetValue(i),"effect"),Is.EqualTo(i));
        foreach(string path in new[]{"Assets/Render/Shader.shadergraph","Assets/Render/Shader 1.shadergraph"})
        {
            var shader=AssetDatabase.LoadAssetAtPath<Shader>(path);var material=new Material(shader);
            try{foreach(string property in new[]{"_PrimaryColor","_SecondaryColor","_AccentColor","_WhiteReference","_GrayReference","_BlueReference","_SurfaceMode","_SurfaceEffectColor","_SurfaceIntensity","_SurfaceMask","_SurfaceUVRect","_SurfaceYOffset"})Assert.That(material.HasProperty(property),Is.True,path+" "+property);}
            finally{UnityEngine.Object.DestroyImmediate(material);}
        }
    }
    [TestCase(null)] [TestCase("")] [TestCase("missing-material")] [TestCase(" damaged id ")]
    public void MissingOrUnknownIdResolvesToMatte(string id)
    {
        var definition=Call(Catalog(),"Resolve",Settings(id));Assert.That(Get(definition,"id"),Is.EqualTo("matte"));
        var legacy=JsonUtility.FromJson("{}",T("SaveShip"));var field=Get(legacy,"surface");
        Assert.DoesNotThrow(()=>Call(Catalog(),"Resolve",field));
    }
    [TestCase("matte",0)] [TestCase("metallic",1)] [TestCase("satin",2)] [TestCase("pearlescent",3)] [TestCase("holographic",4)] [TestCase("emissive",5)]
    public void SurfaceUsesPropertyBlockAndSurvivesPalettePresets(string id,int mode)
    {
        var go=new GameObject("surface fixture",typeof(SpriteRenderer));var material=new Material(AssetDatabase.LoadAssetAtPath<Shader>("Assets/Render/Shader.shadergraph"));
        try
        {
            var renderer=go.GetComponent<SpriteRenderer>();renderer.sharedMaterial=material;
            var applier=T("ShipColorMaterialApplier").GetMethod("ForShip").Invoke(null,new object[]{go});
            var palette=Activator.CreateInstance(T("ShipColorPalette"));Set(palette,"primary",Color.cyan);Set(palette,"secondary",Color.blue);Set(palette,"accent",Color.magenta);
            Call(applier,"Apply",palette);Call(applier,"ApplySurface",Catalog(),Settings(id));
            var block=new MaterialPropertyBlock();renderer.GetPropertyBlock(block);
            Assert.That(block.GetFloat("_SurfaceMode"),Is.EqualTo(mode));Assert.That(block.GetColor("_PrimaryColor"),Is.EqualTo(Color.cyan));Assert.That(block.GetColor("_SurfaceEffectColor"),Is.EqualTo(Color.magenta));
            Set(palette,"primary",Color.green);Call(applier,"Apply",palette);renderer.GetPropertyBlock(block);
            Assert.That(block.GetFloat("_SurfaceMode"),Is.EqualTo(mode));Assert.That(block.GetColor("_PrimaryColor"),Is.EqualTo(Color.green));Assert.That(renderer.sharedMaterial,Is.SameAs(material));Assert.That(material.GetFloat("_SurfaceMode"),Is.Zero);
        }
        finally{UnityEngine.Object.DestroyImmediate(go);UnityEngine.Object.DestroyImmediate(material);}
    }
    [TestCase("matte",0)] [TestCase("metallic",1)] [TestCase("satin",2)]
    [TestCase("pearlescent",3)] [TestCase("holographic",4)] [TestCase("emissive",5)]
    public void WeaponsInheritHullSurfaceAndPaletteWithSixPixelOffset(string id, int mode)
    {
        var hull = new GameObject("hull", typeof(SpriteRenderer));
        hull.GetComponent<SpriteRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Render/New Material.mat");
        try
        {
            var applier = T("ShipColorMaterialApplier").GetMethod("ForShip").Invoke(null, new object[] { hull });
            var weapon = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefub/Weapons/MiniGun.prefab"), hull.transform);
            var palette = Activator.CreateInstance(T("ShipColorPalette")); Set(palette, "primary", Color.cyan);
            Call(applier, "Apply", palette); Call(applier, "ApplySurface", Catalog(), Settings(id));
            var block = new MaterialPropertyBlock(); weapon.GetComponent<SpriteRenderer>().GetPropertyBlock(block);
            Assert.That(block.GetFloat("_SurfaceMode"), Is.EqualTo(mode));
            Assert.That(block.GetColor("_SurfaceEffectColor"), Is.EqualTo(Color.magenta));
            Assert.That(block.GetFloat("_SurfaceYOffset") * weapon.GetComponent<SpriteRenderer>().sprite.rect.height,
                Is.EqualTo(6f).Within(.0001f));
            var body = new MaterialPropertyBlock(); hull.GetComponent<SpriteRenderer>().GetPropertyBlock(body);
            Assert.That(body.GetFloat("_SurfaceYOffset"), Is.Zero);
            Assert.That(block.GetFloat("_SurfaceSpeed"), Is.EqualTo(body.GetFloat("_SurfaceSpeed")));
            Assert.That(block.GetColor("_PrimaryColor"), Is.EqualTo(Color.cyan));
        }
        finally { UnityEngine.Object.DestroyImmediate(hull); }
    }
    [Test] public void PersistenceBattleAndCheckpointCarryIndependentMaterialPaletteAndTrail()
    {
        string root=Path.Combine(Application.temporaryCachePath,"ShipSurfaceTests",Guid.NewGuid().ToString("N"));
        try
        {
            var manager=Activator.CreateInstance(T("SaveManager"),root);
            foreach(string id in new[]{"holographic","emissive"})
            {
                var ship=JsonUtility.FromJson("{\"shipId\":0,\"shipName\":\""+id+"\",\"hullContentId\":\"0\",\"trail\":{\"styleId\":\"vortex\"}}",T("SaveShip"));
                Set(ship,"surface",Settings(id));Assert.That(Call(manager,"TrySaveNewShip",ship,null),Is.EqualTo(true));
            }
            var restored=Activator.CreateInstance(T("SaveManager"),root);int count=0;
            foreach(var ship in (System.Collections.IEnumerable)restored.GetType().GetProperty("SavedShips").GetValue(restored))
            {
                var battle=T("BattleLaunchService").GetMethod("ToBattleSaveData",F).Invoke(null,new[]{ship});
                var surface=Get(battle,"surface");Assert.That(surface,Is.Not.SameAs(Get(ship,"surface")));Assert.That(Get(surface,"materialId"),Is.EqualTo(Get(ship,"shipName")));
                var checkpoint=JsonUtility.FromJson(JsonUtility.ToJson(battle),T("SaveData"));var saved=Call(checkpoint,"ConvertToSaveShip");
                Assert.That(Get(Get(saved,"surface"),"materialId"),Is.EqualTo(Get(ship,"shipName")));Assert.That(Get(Get(saved,"surface"),"effectColor"),Is.EqualTo(Color.magenta));Assert.That(Get(Get(saved,"trail"),"styleId"),Is.EqualTo("vortex"));count++;
            }
            Assert.That(count,Is.EqualTo(2));
        }
        finally{if(Directory.Exists(root))Directory.Delete(root,true);}
    }
}

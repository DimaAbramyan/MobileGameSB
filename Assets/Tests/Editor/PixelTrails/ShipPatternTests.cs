using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public sealed class ShipPatternTests
{
    const BindingFlags F=BindingFlags.Instance|BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
    static Type T(string name)=>Type.GetType(name+", Assembly-CSharp",true);
    static object Call(object target,string name,params object[] args)=>target.GetType().GetMethod(name,F).Invoke(target,args);
    static object Get(object target,string name)=>target.GetType().GetField(name,F).GetValue(target);
    static void Set(object target,string name,object value)=>target.GetType().GetField(name,F).SetValue(target,value);
    static object Catalog()=>AssetDatabase.LoadAssetAtPath("Assets/Config/ShipPatterns/ShipPatternCatalog.asset",T("ShipPatternCatalog"));
    static object Settings(string id)=>JsonUtility.FromJson("{\"patternId\":\""+id+"\",\"color\":{\"r\":1,\"g\":0.2,\"b\":0.3,\"a\":1}}",T("ShipPatternSettings"));
    [Test] public void DefinitionsUseRealDistinctPointFilteredMasksAndShaderBindings()
    {
        var patterns=(Array)Get(Catalog(),"patterns");Assert.That(patterns.Length,Is.EqualTo(6));
        var unique=new System.Collections.Generic.HashSet<string>();
        foreach(var pattern in patterns)
        {
            var mask=(Texture2D)Get(pattern,"mask");Assert.That(mask,Is.Not.Null);Assert.That(mask.filterMode,Is.EqualTo(FilterMode.Point));Assert.That(mask.wrapMode,Is.EqualTo(TextureWrapMode.Repeat));Assert.That(mask.mipmapCount,Is.EqualTo(1));
            unique.Add(Convert.ToBase64String(File.ReadAllBytes(AssetDatabase.GetAssetPath(mask))));Assert.That(Get(pattern,"thumbnail"),Is.Not.Null);
        }
        Assert.That(unique.Count,Is.EqualTo(6));
        foreach(string path in new[]{"Assets/Render/Shader.shadergraph","Assets/Render/Shader 1.shadergraph"})
        {
            var shader=AssetDatabase.LoadAssetAtPath<Shader>(path);var material=new Material(shader);
            try{foreach(string p in new[]{"_PatternEnabled","_PatternColor","_PatternTex","_PatternTransform","_PatternSpriteSize","_SurfaceMode"})Assert.That(material.HasProperty(p),Is.True,path+" "+p);}
            finally{UnityEngine.Object.DestroyImmediate(material);}
        }
    }
    [TestCase("none")] [TestCase("stripes")] [TestCase("diagonal-stripes")] [TestCase("hexagonal")] [TestCase("camouflage")] [TestCase("circuit")]
    public void PatternCoexistsWithPaletteMaterialAndUsesSourcePixelWeaponOffset(string id)
    {
        var hull=new GameObject("hull",typeof(SpriteRenderer));hull.GetComponent<SpriteRenderer>().sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>("Assets/Render/New Material.mat");
        try
        {
            var weapon=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefub/Weapons/MiniGun.prefab"),hull.transform);
            var applier=T("ShipColorMaterialApplier").GetMethod("ForShip").Invoke(null,new object[]{hull});
            var palette=Activator.CreateInstance(T("ShipColorPalette"));Set(palette,"primary",Color.cyan);Call(applier,"Apply",palette);
            var surface=JsonUtility.FromJson("{\"materialId\":\"holographic\"}",T("ShipSurfaceSettings"));
            var surfaces=AssetDatabase.LoadAssetAtPath("Assets/Config/ShipSurfaces/ShipSurfaceCatalog.asset",T("ShipSurfaceCatalog"));Call(applier,"ApplySurface",surfaces,surface);Call(applier,"ApplyPattern",Catalog(),Settings(id));
            var block=new MaterialPropertyBlock();weapon.GetComponent<SpriteRenderer>().GetPropertyBlock(block);
            Assert.That(block.GetFloat("_PatternEnabled"),Is.EqualTo(id=="none"?0:1));Assert.That(block.GetFloat("_SurfaceMode"),Is.EqualTo(4));Assert.That(block.GetColor("_PrimaryColor"),Is.EqualTo(Color.cyan));
            var transform=block.GetVector("_PatternTransform");Assert.That(transform.x,Is.Zero);Assert.That(transform.y,Is.EqualTo(6.5f));Assert.That(transform.z,Is.EqualTo(1));
            Assert.That(block.GetVector("_PatternSpriteSize").y,Is.EqualTo(weapon.GetComponent<SpriteRenderer>().sprite.rect.height));
            var receiver=weapon.GetComponent(T("ShipColorMaterialApplier"));Set(receiver,"weaponPatternOffsetPixels",new Vector2(3,7));Set(receiver,"weaponPatternScale",2f);
            Call(applier,"ApplyPattern",Catalog(),Settings(id));weapon.GetComponent<SpriteRenderer>().GetPropertyBlock(block);
            Assert.That(block.GetVector("_PatternTransform"),Is.EqualTo(new Vector4(3,7,2,.65f)));
            Set(palette,"primary",Color.green);Call(applier,"Apply",palette);weapon.GetComponent<SpriteRenderer>().GetPropertyBlock(block);
            Assert.That(block.GetFloat("_PatternEnabled"),Is.EqualTo(id=="none"?0:1));Assert.That(block.GetFloat("_SurfaceMode"),Is.EqualTo(4));
        }
        finally{UnityEngine.Object.DestroyImmediate(hull);}
    }
    [TestCase(null)] [TestCase("missing")] [TestCase("")]
    public void UnknownAndLegacyResolveToNone(string id)
    {
        var legacy=JsonUtility.FromJson("{}",T("SaveShip"));Assert.DoesNotThrow(()=>Call(Catalog(),"Resolve",Get(legacy,"pattern")));
        var settings=Settings("none");Set(settings,"patternId",id);Assert.That(Get(Call(Catalog(),"Resolve",settings),"id"),Is.EqualTo("none"));
    }
    [Test] public void SaveLoadBattleCheckpointKeepPatternAndExistingAppearance()
    {
        string root=Path.Combine(Application.temporaryCachePath,"PatternTests",Guid.NewGuid().ToString("N"));
        try
        {
            var manager=Activator.CreateInstance(T("SaveManager"),root);
            var ship=JsonUtility.FromJson("{\"shipId\":0,\"shipName\":\"Pattern fixture\",\"hullContentId\":\"0\",\"surface\":{\"materialId\":\"metallic\"},\"trail\":{\"styleId\":\"vortex\"}}",T("SaveShip"));Set(ship,"pattern",Settings("circuit"));
            Assert.That(Call(manager,"TrySaveNewShip",ship,null),Is.EqualTo(true));
            var restored=Activator.CreateInstance(T("SaveManager"),root);
            foreach(var saved in (System.Collections.IEnumerable)restored.GetType().GetProperty("SavedShips").GetValue(restored))
            {
                var battle=T("BattleLaunchService").GetMethod("ToBattleSaveData",F).Invoke(null,new[]{saved});
                Assert.That(Get(battle,"pattern"),Is.Not.SameAs(Get(saved,"pattern")));
                var recovered=Call(JsonUtility.FromJson(JsonUtility.ToJson(battle),T("SaveData")),"ConvertToSaveShip");
                Assert.That(Get(Get(recovered,"pattern"),"patternId"),Is.EqualTo("circuit"));Assert.That(Get(Get(recovered,"surface"),"materialId"),Is.EqualTo("metallic"));Assert.That(Get(Get(recovered,"trail"),"styleId"),Is.EqualTo("vortex"));
            }
        }
        finally{if(Directory.Exists(root))Directory.Delete(root,true);}
    }
    [TestCase(1080,720)] [TestCase(720,900)] [TestCase(1440,850)]
    public void SquareGridFitsThreeByTwoAndScrollsBeyondSix(int width,int height)
    {
        var scroll=new GameObject("scroll",typeof(RectTransform));var viewport=new GameObject("viewport",typeof(RectTransform));var root=new GameObject("catalog",typeof(RectTransform),typeof(GridLayoutGroup));
        try
        {
            ((RectTransform)scroll.transform).sizeDelta=new Vector2(width,height);viewport.transform.SetParent(scroll.transform,false);
            var view=(RectTransform)viewport.transform;view.anchorMin=Vector2.zero;view.anchorMax=Vector2.one;view.sizeDelta=Vector2.zero;
            root.transform.SetParent(viewport.transform,false);((RectTransform)root.transform).sizeDelta=new Vector2(width,100);
            var grid=root.GetComponent<GridLayoutGroup>();grid.padding=new RectOffset(12,12,12,12);grid.spacing=new Vector2(14,14);
            var layout=root.AddComponent(T("CraftCatalogGridLayout"));Call(layout,"Refresh");
            Assert.That(grid.constraintCount,Is.EqualTo(3));Assert.That(grid.cellSize.x,Is.EqualTo(grid.cellSize.y));
            Assert.That(grid.cellSize.y*2+grid.padding.vertical+grid.spacing.y,Is.LessThanOrEqualTo(height+.01f));
            for(int i=0;i<7;i++)new GameObject("card",typeof(RectTransform)).transform.SetParent(root.transform,false);
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)root.transform);
            Assert.That(LayoutUtility.GetPreferredHeight((RectTransform)root.transform),Is.GreaterThan(view.rect.height));
        }
        finally{UnityEngine.Object.DestroyImmediate(scroll);}
    }
}

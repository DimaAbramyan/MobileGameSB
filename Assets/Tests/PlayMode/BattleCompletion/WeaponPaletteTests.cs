#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
public sealed class WeaponPaletteTests
{
    const BindingFlags Flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
    readonly List<GameObject> objects=new();
    static Type T(string name)=>Type.GetType(name+", Assembly-CSharp",true);
    static object Call(object target,string method,params object[] args)=>target.GetType().GetMethod(method,Flags).Invoke(target,args);
    static object Palette(Color primary)=>JsonUtility.FromJson("{\"primary\":{\"r\":"+primary.r.ToString(System.Globalization.CultureInfo.InvariantCulture)+",\"g\":0,\"b\":0,\"a\":1},\"secondary\":{\"r\":0,\"g\":1,\"b\":0,\"a\":1},\"accent\":{\"r\":0,\"g\":0,\"b\":1,\"a\":1}}",T("ShipColorPalette"));
    Component Ship(string name)
    {
        var go=new GameObject(name);objects.Add(go);
        return go.AddComponent(T("ShipColorMaterialApplier"));
    }
    GameObject Weapon(Component owner)
    {
        var go=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefub/Weapons/MiniGun.prefab"),owner.transform);
        objects.Add(go);Call(go.GetComponent(T("ShipColorMaterialApplier")),"OnTransformParentChanged");return go;
    }
    static Color Read(GameObject go,string property)
    {
        var block=new MaterialPropertyBlock();go.GetComponent<SpriteRenderer>().GetPropertyBlock(block);return block.GetColor(property);
    }
    [TearDown] public void Cleanup(){foreach(var go in objects)if(go!=null)UnityEngine.Object.DestroyImmediate(go);objects.Clear();}
    [Test] public void MiniGunUsesRgbSpriteMaskAndAllSixPropertiesWithoutChangingSharedMaterial()
    {
        var owner=Ship("owner");var palette=Palette(Color.red);
        var material=AssetDatabase.LoadAssetAtPath<Material>("Assets/Render/New Material.mat");
        string before=EditorJsonUtility.ToJson(material);
        Call(owner,"Apply",palette);var weapon=Weapon(owner);
        Assert.That(weapon.GetComponent<SpriteRenderer>().sprite.name,Is.EqualTo(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefub/Weapons/MiniGun.prefab").GetComponent<SpriteRenderer>().sprite.name));
        Assert.That(Read(weapon,"_PrimaryColor"),Is.EqualTo(Color.red));
        Assert.That(Read(weapon,"_SecondaryColor"),Is.EqualTo(Color.green));
        Assert.That(Read(weapon,"_AccentColor"),Is.EqualTo(Color.blue));
        foreach(var property in new[]{"_WhiteReference","_GrayReference","_BlueReference"})
            Assert.That(((Vector4)Read(weapon,property) - (Vector4)material.GetColor(property)).magnitude,Is.LessThan(0.00001f));
        var block=new MaterialPropertyBlock();weapon.GetComponent<SpriteRenderer>().GetPropertyBlock(block);
        Assert.That(block.GetTexture("_SpaceShipMask"),Is.EqualTo(weapon.GetComponent<SpriteRenderer>().sprite.texture));
        Assert.That(weapon.GetComponent<SpriteRenderer>().sharedMaterial,Is.SameAs(material));
        Assert.That(EditorJsonUtility.ToJson(material),Is.EqualTo(before));
    }
    [Test] public void TwoShipsPaletteChangesReplacementAndReparentRemainIndependent()
    {
        var first=Ship("first");var second=Ship("second");
        Call(first,"Apply",Palette(Color.red));Call(second,"Apply",Palette(Color.black));
        var a=Weapon(first);var b=Weapon(second);
        Call(first,"Apply",Palette(new Color(.5f,0,0,1)));
        Assert.That(Read(a,"_PrimaryColor").r,Is.EqualTo(.5f));Assert.That(Read(b,"_PrimaryColor"),Is.EqualTo(Color.black));
        a.transform.SetParent(second.transform);Call(a.GetComponent(T("ShipColorMaterialApplier")),"OnTransformParentChanged");
        Assert.That(Read(a,"_PrimaryColor"),Is.EqualTo(Color.black));
        var replacement=Weapon(first);Assert.That(Read(replacement,"_PrimaryColor").r,Is.EqualTo(.5f));
        first.gameObject.SetActive(false);first.gameObject.SetActive(true);
        Assert.That(Read(replacement,"_PrimaryColor").r,Is.EqualTo(.5f));
    }
    [Test] public void SaveDataAndCheckpointRoundTripCarryDetachedPalette()
    {
        var save=Activator.CreateInstance(T("SaveData"));T("SaveData").GetField("colors").SetValue(save,Palette(Color.red));
        var restored=JsonUtility.FromJson(JsonUtility.ToJson(save),T("SaveData"));
        var ship=Call(restored,"ConvertToSaveShip");
        var palette=T("SaveShip").GetField("colors").GetValue(ship);
        T("ShipColorPalette").GetField("primary").SetValue(palette,Color.black);
        Assert.That((Color)T("ShipColorPalette").GetField("primary").GetValue(T("SaveData").GetField("colors").GetValue(restored)),Is.EqualTo(Color.red));
        var checkpoint=Activator.CreateInstance(T("WaveCheckpointData"));var loadouts=Array.CreateInstance(T("SaveData"),1);loadouts.SetValue(save,0);T("WaveCheckpointData").GetField("loadouts").SetValue(checkpoint,loadouts);
        var recovered=JsonUtility.FromJson(JsonUtility.ToJson(checkpoint),T("WaveCheckpointData"));
        var data=((Array)T("WaveCheckpointData").GetField("loadouts").GetValue(recovered)).GetValue(0);
        var owner=Ship("restored");Call(owner,"Apply",T("SaveData").GetField("colors").GetValue(data));var weapon=Weapon(owner);
        Assert.That(Read(weapon,"_PrimaryColor"),Is.EqualTo(Color.red));
        var legacy=JsonUtility.FromJson("{}",T("SaveData"));
        Assert.DoesNotThrow(()=>Call(legacy,"ConvertToSaveShip"));
    }
    [Test] public void BattleLaunchCopiesSavedPaletteWithoutSharingMutableState()
    {
        var ship=Activator.CreateInstance(T("SaveShip"),0,Array.CreateInstance(T("WeaponDataSer"),0),"test","test");
        T("SaveShip").GetField("colors").SetValue(ship,Palette(Color.red));
        var data=T("BattleLaunchService").GetMethod("ToBattleSaveData",Flags).Invoke(null,new[]{ship});
        var color=T("SaveData").GetField("colors").GetValue(data);
        T("ShipColorPalette").GetField("primary").SetValue(T("SaveShip").GetField("colors").GetValue(ship),Color.black);
        Assert.That((Color)T("ShipColorPalette").GetField("primary").GetValue(color),Is.EqualTo(Color.red));
    }
    [Test] public void ReplacingSpriteUpdatesRgbMaskUsingSpriteCallback()
    {
        var owner=Ship("owner");Call(owner,"Apply",Palette(Color.red));var weapon=Weapon(owner);
        var texture=new Texture2D(4,4);var sprite=Sprite.Create(texture,new Rect(0,0,4,4),new Vector2(.5f,.5f),4);
        try
        {
            weapon.GetComponent<SpriteRenderer>().sprite=sprite;
            var block=new MaterialPropertyBlock();weapon.GetComponent<SpriteRenderer>().GetPropertyBlock(block);
            Assert.That(block.GetTexture("_SpaceShipMask"),Is.SameAs(texture));
            Assert.That(block.GetColor("_PrimaryColor"),Is.EqualTo(Color.red));
        }
        finally {UnityEngine.Object.DestroyImmediate(sprite);UnityEngine.Object.DestroyImmediate(texture);}
    }
    [Test] public void GameplayCatalogVisualsContainRealPaletteRenderers()
    {
        foreach(string guid in AssetDatabase.FindAssets("t:HullContentDefinition"))
        {
            var hull=AssetDatabase.LoadAssetAtPath(AssetDatabase.GUIDToAssetPath(guid),T("HullContentDefinition"));
            var source=(GameObject)hull.GetType().GetProperty("Prefab").GetValue(hull);
            var gameplay=(GameObject)hull.GetType().GetProperty("GameplayPrefab").GetValue(hull);
            if(source==null||gameplay==null||source==gameplay)continue;
            bool colorable=false;foreach(var r in source.GetComponentsInChildren<SpriteRenderer>(true))
                if(r.sharedMaterial!=null&&r.sharedMaterial.HasProperty("_PrimaryColor"))colorable=true;
            if(!colorable)continue;
            var applier=gameplay.GetComponent(T("ShipColorMaterialApplier"));
            Assert.That(applier,Is.Not.Null,gameplay.name);
            var targets=(Renderer[])applier.GetType().GetField("targetRenderers",Flags).GetValue(applier);
            Assert.That(targets.Length,Is.GreaterThan(0),gameplay.name);
            foreach(var r in targets){Assert.That(r,Is.Not.Null);Assert.That(r.sharedMaterial.HasProperty("_SpaceShipMask"),Is.True);}
        }
    }
    [Test] public void ActualMiniGunRendererIsVisible()
    {
        var renderer=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefub/Weapons/MiniGun.prefab").GetComponent<SpriteRenderer>();
        Assert.That(renderer.color.a,Is.GreaterThan(0));Assert.That(renderer.sprite,Is.Not.Null);
        Assert.That(renderer.sortingOrder,Is.GreaterThan(0));
    }
    [Test] public void StudioAssignmentCreatesPaletteVisualAndSuppressesOldIcon()
    {
        var host=new GameObject("preview controller");objects.Add(host);host.SetActive(false);
        var controller=host.AddComponent(T("HullPreviewController"));
        var hull=new GameObject("preview hull");objects.Add(hull);hull.transform.localScale=Vector3.one*1.5f;
        var mount=new GameObject("mount");objects.Add(mount);mount.transform.SetParent(hull.transform,false);mount.transform.localScale=Vector3.one*.1f;
        var owner=hull.AddComponent(T("ShipColorMaterialApplier"));Call(owner,"Apply",Palette(Color.red));
        var slotType=T("HullPreviewController").GetNestedType("PreviewWeaponSlot",Flags);
        var slot=Activator.CreateInstance(slotType,true);slotType.GetField("WeaponMount").SetValue(slot,mount.transform);
        var prefabGuid=AssetDatabase.FindAssets("CraftWeaponSlotButton t:Prefab")[0];
        var button=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(prefabGuid)));
        objects.Add(button);slotType.GetField("Button").SetValue(slot,button.GetComponent(T("CraftWeaponSlotButton")));
        controller.GetType().GetField("previewInstance",Flags).SetValue(controller,hull);
        ((System.Collections.IDictionary)controller.GetType().GetField("previewWeaponSlotsById",Flags).GetValue(controller)).Add("test",slot);
        var weaponAsset=AssetDatabase.LoadAssetAtPath("Assets/GameContent/Weapons/Data/MiniGunContent.asset",T("WeaponContentDefinition"));
        Call(controller,"HandleWeaponAssignmentChanged","test",weaponAsset);
        var instance=(GameObject)slotType.GetField("WeaponPreview").GetValue(slot);objects.Add(instance);
        var renderer=instance.GetComponent<SpriteRenderer>();var block=new MaterialPropertyBlock();renderer.GetPropertyBlock(block);
        Assert.That(renderer.sprite.name,Is.EqualTo(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefub/Weapons/MiniGun.prefab").GetComponent<SpriteRenderer>().sprite.name));
        Assert.That(renderer.color.a,Is.GreaterThan(0));
        Assert.That(block.GetTexture("_SpaceShipMask"),Is.SameAs(renderer.sprite.texture));
        var slotButton=button.GetComponent(T("CraftWeaponSlotButton"));
        var icon=(Behaviour)slotButton.GetType().GetField("weaponIcon",Flags).GetValue(slotButton);
        Assert.That(icon.enabled,Is.False);
    }
    [TestCase(0.5f)]
    [TestCase(1f)]
    [TestCase(2f)]
    public void StudioVisualScaleOnlyMultipliesUiSurface(float scale)
    {
        var meta=ScriptableObject.CreateInstance(T("ShipMetaConfig"));
        var host=new GameObject("scale controller");objects.Add(host);host.SetActive(false);
        var controller=host.AddComponent(T("HullPreviewController"));
        var imageObject=new GameObject("preview surface",typeof(RectTransform));objects.Add(imageObject);
        var previewImageField=controller.GetType().GetField("previewImage",Flags);
        var image=imageObject.AddComponent(previewImageField.FieldType);
        var hull=new GameObject("visual instance");objects.Add(hull);hull.transform.localScale=new Vector3(2,3,4);
        try
        {
            T("ShipMetaConfig").GetField("visualScale",Flags).SetValue(meta,scale);
            controller.GetType().GetField("studioMeta",Flags).SetValue(controller,meta);
            controller.GetType().GetField("previewScale",Flags).SetValue(controller,1.25f);
            controller.GetType().GetField("previewInstance",Flags).SetValue(controller,hull);
            previewImageField.SetValue(controller,image);
            Call(controller,"ApplyPreviewScale");Call(controller,"ApplyPreviewScale");
            Assert.That(imageObject.transform.localScale,Is.EqualTo(Vector3.one*(scale*1.25f)));
            Assert.That(hull.transform.localScale,Is.EqualTo(new Vector3(2,3,4)));
            controller.GetType().GetField("studioMeta",Flags).SetValue(controller,null);
            Call(controller,"ApplyPreviewScale");
            Assert.That(imageObject.transform.localScale,Is.EqualTo(Vector3.one*1.25f));
        }
        finally {UnityEngine.Object.DestroyImmediate(meta);}
    }
    [Test] public void StudioVisualScaleDefaultsAndInvalidValuesAreSafe()
    {
        var meta=ScriptableObject.CreateInstance(T("ShipMetaConfig"));
        try
        {
            var property=T("ShipMetaConfig").GetProperty("VisualScale");
            Assert.That(property.GetValue(meta),Is.EqualTo(1f));
            foreach(float value in new[]{float.NaN,float.PositiveInfinity,float.NegativeInfinity})
            {
                T("ShipMetaConfig").GetField("visualScale",Flags).SetValue(meta,value);
                Assert.That(property.GetValue(meta),Is.EqualTo(1f));
            }
            T("ShipMetaConfig").GetField("visualScale",Flags).SetValue(meta,0f);
            Assert.That(property.GetValue(meta),Is.EqualTo(.01f));
        }
        finally {UnityEngine.Object.DestroyImmediate(meta);}
    }
    [Test] public void UnregisteredVfxRendererKeepsItsPropertyBlock()
    {
        var owner=Ship("owner");var vfx=new GameObject("vfx");objects.Add(vfx);vfx.transform.SetParent(owner.transform);
        var renderer=vfx.AddComponent<SpriteRenderer>();renderer.sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>("Assets/Render/New Material.mat");
        var block=new MaterialPropertyBlock();block.SetColor("_PrimaryColor",Color.magenta);renderer.SetPropertyBlock(block);
        Call(owner,"Apply",Palette(Color.red));renderer.GetPropertyBlock(block);
        Assert.That(block.GetColor("_PrimaryColor"),Is.EqualTo(Color.magenta));
    }
}
#endif


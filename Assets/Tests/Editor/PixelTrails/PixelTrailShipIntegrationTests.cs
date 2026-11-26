using System;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class PixelTrailShipIntegrationTests
{
    const BindingFlags All=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    static Type T(string n)=>Type.GetType(n+", Assembly-CSharp",true);
    static object Call(object o,string m,params object[] args)=>o.GetType().GetMethod(m,All).Invoke(o,args);
    [Test] public void ProtectionContractIncludesPhaseAndConversionWithoutChangingTheDamageGate()
    {
        var root=new GameObject("Protection contract");root.SetActive(false);
        try
        {
            var ship=root.AddComponent(T("ParentShip"));var phase=root.AddComponent(T("ShipIntangibleState"));
            T("ParentShip").GetField("intangibleState",All).SetValue(ship,phase);
            bool Protected()=>(bool)T("ParentShip").GetProperty("HasFullDamageProtection").GetValue(ship);
            Assert.That(Protected(),Is.False);
            Call(phase,"Enter");Assert.That(Protected(),Is.True);Call(phase,"Exit");Assert.That(Protected(),Is.False);
            var conversion=root.AddComponent(T("ConvertToHealthAbility"));Call(conversion,"Init",ship);
            T("ParentShip").GetField("activeAbility",All).SetValue(ship,conversion);
            Call(conversion,"SubscribeConversion");Assert.That(Protected(),Is.True);
            Assert.That(T("ParentShip").GetProperty("IsDamageInvulnerable").GetValue(ship),Is.EqualTo(false),"Conversion must still receive/heal incoming damage");
            Call(conversion,"UnsubscribeConversion");Assert.That(Protected(),Is.False);
            var settings=Activator.CreateInstance(T("GameSettings"));T("GameSettings").GetProperty("IsGodModeOn").SetValue(settings,true);
            T("ParentShip").GetField("protectionGameSettings",All).SetValue(ship,settings);Assert.That(Protected(),Is.True);
        }
        finally{UnityEngine.Object.DestroyImmediate(root);}
    }
    [Test] public void SustainedStationaryDistanceEmissionAndSpeedScalingDoNotMutateProfile()
    {
        var p=ScriptableObject.CreateInstance(T("PixelTrailProfile"));
        try
        {
            T("PixelTrailProfile").GetField("emissionMode").SetValue(p,Enum.Parse(T("PixelTrailEmissionMode"),"Distance"));
            T("PixelTrailProfile").GetField("stationaryEmission").SetValue(p,false);
            T("PixelTrailProfile").GetField("emissionRate").SetValue(p,100f);
            var original=Activator.CreateInstance(T("PixelTrailEmissionScheduler"));var ship=Activator.CreateInstance(T("PixelTrailEmissionScheduler"));
            Call(original,"Prepare",0f,1f,p);Call(ship,"PrepareScaled",0f,1f,p,.5f,true);
            object[] args={0f,0u};int count=0;while((bool)Call(ship,"TryNext",args))count++;
            Assert.That(count,Is.EqualTo(50));Assert.That(Call(original,"TryNext",args),Is.EqualTo(false));
            Assert.That(T("PixelTrailProfile").GetField("emissionRate").GetValue(p),Is.EqualTo(100f));
            Call(ship,"Reset");Call(ship,"PrepareScaled",0f,.01f,p,1f,true);count=0;while((bool)Call(ship,"TryNext",args))count++;
            Assert.That(count,Is.EqualTo(1),"Resume contains no disabled-time backlog");
        }
        finally{UnityEngine.Object.DestroyImmediate(p);}
    }
    [Test] public void ConfiguredGameplayPrefabsUseVerifiedChildMountsAndNoEmbeddedSystems()
    {
        foreach(string path in new[]{"Assets/Prefub/Ships/Arkanoid.prefab","Assets/GameContent/Hulls/Gameplay/BlackHoleCraft.prefab","Assets/GameContent/Hulls/Gameplay/HuskarCraft.prefab","Assets/GameContent/Hulls/Gameplay/OrbitCraft.prefab"})
        {
            var root=AssetDatabase.LoadAssetAtPath<GameObject>(path);var controller=root.GetComponent(T("ShipPixelTrailController"));Assert.That(controller,Is.Not.Null,path);
            var data=new SerializedObject(controller);var mounts=data.FindProperty("mounts");Assert.That(mounts.arraySize,Is.GreaterThan(0));
            var seen=new System.Collections.Generic.HashSet<Transform>();
            for(int i=0;i<mounts.arraySize;i++)
            {
                var m=mounts.GetArrayElementAtIndex(i);var point=(Transform)m.FindPropertyRelative("point").objectReferenceValue;
                Assert.That(point!=null&&point.IsChildOf(root.transform),Is.True);Assert.That(seen.Add(point),Is.True);
                Assert.That(m.FindPropertyRelative("profile").objectReferenceValue,Is.Not.Null);
            }
            Assert.That(root.GetComponentsInChildren(T("PixelTrailSystem"),true).Length,Is.Zero);
        }
    }
    [Test] public void AllAuthoredEnemyProjectileRenderersAreAboveTheIntegratedTrailPolicy()
    {
        int count=0;
        foreach(string guid in AssetDatabase.FindAssets("t:Prefab",new[]{"Assets/Prefub/Enemy Projectiles"}))
        {
            var root=AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
            foreach(var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                Assert.That(renderer.sortingLayerID,Is.Zero);Assert.That(renderer.sortingOrder,Is.GreaterThan(-1));
                foreach(var material in renderer.sharedMaterials)if(material!=null)Assert.That(material.renderQueue,Is.GreaterThanOrEqualTo(3000));count++;
            }
        }
        Assert.That(count,Is.GreaterThanOrEqualTo(5));
    }
}

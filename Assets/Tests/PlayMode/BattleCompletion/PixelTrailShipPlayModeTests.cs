#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

public sealed partial class PixelTrailShipPlayModeTests
{
    const BindingFlags F=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    static Type T(string n)=>Type.GetType(n+", Assembly-CSharp",true);
    static object Call(object o,string m,params object[] a)=>o.GetType().GetMethod(m,F).Invoke(o,a);
    static object Read(object o,string p)=>o.GetType().GetProperty(p).GetValue(o);
    static void Set(object o,string f,object v)=>o.GetType().GetField(f,F).SetValue(o,v);
    static object Cell(object b,int i)=>b.GetType().GetProperty("Item").GetValue(b,new object[]{i});
    static V Field<V>(object o,string f)=>(V)o.GetType().GetField(f,F).GetValue(o);
    readonly List<ScriptableObject> profiles=new();GameObject root;Component player,selection,first,second,firstController;object firstProfile;float oldScale;
    ScriptableObject Profile()
    {
        var p=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Config/PixelTrails/PixelTrailShipDefault.asset"));
        Set(p,"lifetime",1.2f);Set(p,"emissionRate",80f);Set(p,"maxActiveCells",200);profiles.Add(p);return p;
    }
    Component Ship(string name,ScriptableObject[] sources)
    {
        var go=new GameObject(name);go.transform.SetParent(root.transform,false);var ship=go.AddComponent(T("ParentShip"));
        var asset=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefub/Ships/Arkanoid.prefab").GetComponent(T("ParentShip"));Set(ship,"ShipData",Field<object>(asset,"ShipData"));Set(ship,"healthDamageProjectileClearRadius",0f);
        go.AddComponent(T("WeaponController"));var controller=go.AddComponent(T("ShipPixelTrailController"));
        var mounts=Array.CreateInstance(T("ShipPixelTrailMount"),sources.Length);
        for(int i=0;i<sources.Length;i++)
        {
            var point=new GameObject("Engine "+i).transform;point.SetParent(go.transform,false);point.localPosition=new Vector3(i*.2f,-.3f);
            var m=Activator.CreateInstance(T("ShipPixelTrailMount"));Set(m,"point",point);Set(m,"profile",sources[i]);Set(m,"seedOffset",i*104729);mounts.SetValue(m,i);
        }
        Set(controller,"mounts",mounts);return ship;
    }
    IEnumerator Setup(bool mixed=false)
    {
        oldScale=Time.timeScale;Time.timeScale=1;
        root=new GameObject("Trail team",typeof(Rigidbody2D));root.SetActive(false);player=root.AddComponent(T("PlayerController"));((Behaviour)player).enabled=false;selection=root.AddComponent(T("ShipSelect"));
        var a=Profile();firstProfile=a;var b=mixed?Profile():a;first=Ship("First",new[]{a,b});second=Ship("Second",new[]{a});
        firstController=first.GetComponent(T("ShipPixelTrailController"));root.SetActive(true);yield return null;Call(selection,"InitializeShips");yield return new WaitForSeconds(.12f);
    }
    object Host()=>Read(firstController,"Host");
    Component SystemFor(object profile=null)=>(Component)Call(Host(),"GetSystem",profile??firstProfile);
    object Buffer(object profile=null)=>Read(SystemFor(profile),"Buffer");
    long Births(object profile=null)=>(long)Read(Buffer(profile),"TotalEmitted");
    [UnityTearDown] public IEnumerator Cleanup()
    {
        Time.timeScale=oldScale;if(root!=null)UnityEngine.Object.Destroy(root);yield return null;
        foreach(var p in profiles)UnityEngine.Object.Destroy(p);profiles.Clear();yield return null;
    }
    [UnityTest] public IEnumerator MultipleMountsShareOneMeshAndReinitializationDoesNotDuplicate()
    {
        yield return Setup();Assert.That(Read(Host(),"SystemCount"),Is.EqualTo(1));var system=SystemFor();
        Assert.That(Read(system,"EmitterCount"),Is.EqualTo(3));Assert.That(system.transform.parent,Is.Null);
        Call(firstController,"Initialize");Call(firstController,"Initialize");Assert.That(Read(system,"EmitterCount"),Is.EqualTo(3));
        Assert.That(Births(),Is.GreaterThan(8));Assert.That((int)Read(Buffer(),"Count"),Is.LessThanOrEqualTo(200));
        var mesh=system.GetComponent<MeshFilter>().sharedMesh;Assert.That(mesh.vertexCount,Is.GreaterThan(0));
        Assert.That(second.GetComponentsInChildren(T("PixelTrailEmitter")).All(e=>!Field<bool>(e,"emitting")),Is.True);
    }
    [UnityTest] public IEnumerator DamagePhaseAndResumeUseRealStateAndDoNotBridgeDisabledMovement()
    {
        yield return Setup();Call(first,"SetHealthPoints",5f);Call(first,"SetShieldPoints",0f);
        Assert.That(Call(first,"TryTakeDamage",1f),Is.EqualTo(true));Assert.That(Read(first,"IsDamageInvulnerable"),Is.EqualTo(true));
        long before=Births();var position=Field<Vector2>(Cell(Buffer(),0),"Position");
        root.transform.position=Vector3.right*7;yield return new WaitForSeconds(.15f);
        Assert.That(Births(),Is.EqualTo(before));Assert.That(Field<Vector2>(Cell(Buffer(),0),"Position"),Is.Not.EqualTo(position));
        yield return new WaitForSeconds(.42f);Assert.That(Births(),Is.GreaterThan(before));
        for(int i=0;i<(int)Read(Buffer(),"Count");i++){float x=Field<Vector2>(Cell(Buffer(),i),"InitialPosition").x;Assert.That(x<1||x>6,Is.True,"No bridge through the invulnerability gap");}
        Call(first,"EnterIntangibleState");Call(first,"EnterIntangibleState");before=Births();yield return new WaitForSeconds(.1f);Assert.That(Births(),Is.EqualTo(before));
        Call(first,"ExitIntangibleState");yield return new WaitForSeconds(.05f);Assert.That(Births(),Is.EqualTo(before));
        Call(first,"ExitIntangibleState");float start=Time.time;yield return new WaitForSeconds(.1f);
        Assert.That(Births()-before,Is.InRange(1L,(long)Math.Ceiling((Time.time-start)*160)+2));
    }
    [UnityTest] public IEnumerator SwitchingDeathDisableAndDeletionKeepResidualParticlesAndReleaseSources()
    {
        yield return Setup();var system=SystemFor();var buffer=Buffer();int count=(int)Read(buffer,"Count");Assert.That(count,Is.GreaterThan(0));
        Call(selection,"SwitchShip");Assert.That(Read(player,"CurrentShip"),Is.SameAs(second));
        Assert.That((int)Read(buffer,"Count"),Is.EqualTo(count));yield return new WaitForSeconds(.1f);
        Call(second,"Dying");Assert.That(Read(player,"CurrentShip"),Is.SameAs(first));Assert.That((bool)Read(second,"IsDestroyed"),Is.True);
        Assert.That((int)Read(buffer,"Count"),Is.GreaterThan(0));Assert.That(Read(system,"EmitterCount"),Is.EqualTo(2));
        first.gameObject.SetActive(false);Assert.That(Read(system,"EmitterCount"),Is.EqualTo(0));Assert.That((int)Read(buffer,"Count"),Is.GreaterThan(0));
        first.gameObject.SetActive(true);yield return new WaitForSeconds(.05f);Assert.That(Read(system,"EmitterCount"),Is.EqualTo(2));
        UnityEngine.Object.Destroy(first.gameObject);yield return null;Assert.That(Read(system,"EmitterCount"),Is.EqualTo(0));Assert.That((int)Read(buffer,"Count"),Is.GreaterThan(0));
        yield return new WaitForSeconds(1.3f);Assert.That(Read(buffer,"Count"),Is.EqualTo(0));
    }
    [UnityTest] public IEnumerator DifferentProfilesSourceToggleAndTurnPreserveOldParticleDirections()
    {
        yield return Setup(true);Assert.That(Read(Host(),"SystemCount"),Is.EqualTo(2));
        var mounts=(Array)Read(firstController,"Mounts");var other=Field<object>(mounts.GetValue(1),"profile");
        long before=Births();long secondBefore=Births(other);Set(mounts.GetValue(0),"emissionEnabled",false);
        yield return new WaitForSeconds(.08f);Assert.That(Births(),Is.EqualTo(before));Assert.That(Births(other),Is.GreaterThan(secondBefore));
        var b=Buffer(other);Vector2 direction=Field<Vector2>(Cell(b,0),"DirectionalVelocity");
        first.transform.rotation=Quaternion.Euler(0,0,90);yield return new WaitForSeconds(.05f);
        Assert.That(Field<Vector2>(Cell(b,0),"DirectionalVelocity"),Is.EqualTo(direction));
        Set(mounts.GetValue(0),"emissionEnabled",true);yield return new WaitForSeconds(.08f);Assert.That(Births(),Is.GreaterThan(before));
    }
    [UnityTest] public IEnumerator RealGameObjectAndEntitiesGraphicsProjectilesRenderAboveTrail()
    {
        oldScale=Time.timeScale;root=new GameObject("Real rendering fixture");root.SetActive(false);
        var cameraObject=new GameObject("Verification Camera",typeof(Camera));cameraObject.transform.SetParent(root.transform,false);var camera=cameraObject.GetComponent<Camera>();
        camera.transform.position=new Vector3(0,0,-10);camera.orthographic=true;camera.orthographicSize=3;camera.backgroundColor=Color.black;camera.clearFlags=CameraClearFlags.SolidColor;
        var target=new RenderTexture(512,512,24);camera.targetTexture=target;var readback=new Texture2D(512,512,TextureFormat.RGB24,false);
        var demo=root.AddComponent(T("PixelTrailRenderOrderDemo"));Set(demo,"bulletPrefab",AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefub/Enemy Projectiles/Bullet.prefab").GetComponent(T("EnemyBullet")));
        Set(demo,"trailProfile",AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Config/PixelTrails/PixelTrailShipDefault.asset"));Set(demo,"testCamera",camera);
        var laser=Read(demo,"LaserSettings");Set(laser,"enableTelegraph",false);Set(laser,"laserDuration",10000f);Set(laser,"fadeInDuration",0f);
        var geometry=Read(laser,"Geometry");Set(geometry,"lengthMode",Enum.Parse(T("EnemyLaserLengthMode"),"Custom"));Set(geometry,"laserLength",1.6f);Set(geometry,"laserWidth",.2f);
        var previous=RenderTexture.active;
        try
        {
            root.SetActive(true);for(int i=0;i<60&&!(bool)Read(demo,"Ready");i++)yield return null;
            Assert.That(Read(demo,"Ready"),Is.EqualTo(true));for(int i=0;i<5;i++)yield return null;
            camera.Render(); RenderTexture.active=target;readback.ReadPixels(new Rect(0,0,512,512),0,0);readback.Apply();
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(Application.dataPath,"../AgentArtifacts/PixelTrailProjectileOverlap-Test.png"),readback.EncodeToPNG());
            var over=new Color[4];var pixels=new Vector3[4];
            for(int i=0;i<4;i++)
            {
                var point=(Vector3)T("PixelTrailRenderOrderDemo").GetMethod("SamplePosition").Invoke(null,new object[]{i});var pixel=camera.WorldToScreenPoint(point);
                pixels[i]=pixel;over[i]=readback.GetPixel(Mathf.RoundToInt(pixel.x),Mathf.RoundToInt(pixel.y));
                Assert.That(Vector3.Distance(new Vector3(over[i].r,over[i].g,over[i].b),new Vector3(1,0,1)),Is.GreaterThan(.05f),"Projectile must alter the magenta underlay, case "+i);
            }
            var system=(Component)Read(demo,"Trail");var renderer=system.GetComponent<MeshRenderer>();Assert.That(renderer.sharedMaterial.renderQueue,Is.EqualTo(3000));Assert.That(renderer.sortingOrder,Is.EqualTo(-1));
            renderer.enabled=false;for(int i=0;i<3;i++)yield return null;
            camera.Render(); RenderTexture.active=target;readback.ReadPixels(new Rect(0,0,512,512),0,0);readback.Apply();
            var transparentReference=readback.GetPixel(Mathf.RoundToInt(pixels[1].x),Mathf.RoundToInt(pixels[1].y));
            Assert.That(over[1].b-transparentReference.b,Is.GreaterThan(.1f),"Transparent projectile must blend with the trail underneath");
            foreach(int i in new[]{0,2,3})
            {
                var baseline=readback.GetPixel(Mathf.RoundToInt(pixels[i].x),Mathf.RoundToInt(pixels[i].y));
                Assert.That(baseline.r+baseline.g+baseline.b,Is.GreaterThan(.15f),"Real projectile missing, case "+i);
                Assert.That(Vector3.Distance(new Vector3(over[i].r,over[i].g,over[i].b),new Vector3(baseline.r,baseline.g,baseline.b)),Is.LessThan(.05f),"Opaque projectile core must match reference without trail, case "+i);
            }
        }
        finally{RenderTexture.active=previous;camera.targetTexture=null;target.Release();UnityEngine.Object.Destroy(target);UnityEngine.Object.Destroy(readback);}
    }
}
#endif

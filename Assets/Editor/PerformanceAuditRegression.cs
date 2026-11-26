using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using Object=UnityEngine.Object;
using UnityEditor;
using UnityEditor.SceneManagement;
using System.Linq;
public static class PerformanceAuditRegression
{
    public static object Boundary()
    {
        if(Application.isPlaying)throw new Exception("Edit Mode required");
        var rows=new List<object>();
        foreach(bool perspective in new[]{false,true}) foreach(bool tilted in new[]{false,true}) rows.Add(Case(perspective,tilted));
        return new {checks=4*2048*2,rows};
    }
    static object Case(bool perspective,bool tilted)
    {
        using var world=new World("Boundary equivalence",WorldFlags.Editor);
        var manager=world.EntityManager;
        var go=new GameObject("Boundary reference camera");go.SetActive(false);var camera=go.AddComponent<Camera>();
        camera.orthographic=!perspective;camera.orthographicSize=6;camera.fieldOfView=60;camera.aspect=720f/1280f;
        camera.transform.position=new Vector3(0,0,-10);camera.transform.rotation=tilted?Quaternion.Euler(17,13,9):Quaternion.identity;
        var rt=new RenderTexture(720,1280,0);camera.targetTexture=rt;
        const int count=2048;var entities=new Entity[count];var expected=new EnemyProjectileScreenState[count];var resolutions=new EnemyProjectileResolution[count];
        var poses=new LocalTransform[count];var data=new EnemyProjectileStaticData[count];var bodies=new EnemyCompositeBounds[count];
        var random=new Unity.Mathematics.Random(53);
        try
        {
            var archetype=manager.CreateArchetype(typeof(EnemyProjectileScreenState),typeof(LocalTransform),typeof(EnemyProjectileStaticData),typeof(EnemyProjectileResolution),typeof(EnemyProjectileHiddenAnchor),typeof(EnemyChildAttackScreenHold),typeof(EnemyProjectileBounceEnabled));
            for(int i=0;i<count;i++)
            {
                entities[i]=manager.CreateEntity(archetype);
                var screen=new EnemyProjectileScreenState{Settings=new EnemyProjectileScreenSettings(i%7!=0,i%2==0?EnemyProjectileBoundaryOffsetMode.Automatic:EnemyProjectileBoundaryOffsetMode.Custom,.15f,i%3==0,(EnemyChildAttackBoundaries)(i%16),i%5==0,i%4),Previous=random.NextFloat2(-10,10),Entered=(byte)(i%2),CompletedBounces=i%3};
                var position=new float3(random.NextFloat2(-10,10),new[]{0f,1f,9f,-11f}[i%4]);
                if(i%31==0&&EnemyEmissionOriginSettings.TryGetGameplayBounds(camera,position.z,out var bounds))position.x=i%2==0?bounds.xMin-.1f:bounds.xMax+.15f;
                var pose=LocalTransform.FromPositionRotationScale(position,quaternion.identity,.5f+i%4*.5f);
                var state=new EnemyProjectileResolution{Kind=i%13==0?EnemyProjectileResolutionKind.Expired:EnemyProjectileResolutionKind.None};
                var staticData=new EnemyProjectileStaticData{Radius=.1f};
                expected[i]=screen;resolutions[i]=state;poses[i]=pose;data[i]=staticData;
                bodies[i]=new EnemyCompositeBounds{Min=position.xy-.3f,Max=position.xy+.4f,CenterMin=position.xy-.2f,CenterMax=position.xy+.2f};
                manager.SetComponentData(entities[i],screen);manager.SetComponentData(entities[i],pose);manager.SetComponentData(entities[i],state);manager.SetComponentData(entities[i],staticData);
                manager.SetComponentEnabled<EnemyProjectileHiddenAnchor>(entities[i],i%11==0);manager.SetComponentEnabled<EnemyChildAttackScreenHold>(entities[i],i%17==0);manager.SetComponentEnabled<EnemyProjectileBounceEnabled>(entities[i],i%3==0);
                if(i%5==0)manager.AddComponentData(entities[i],bodies[i]);
            }
            var system=world.GetOrCreateSystemManaged<EnemyProjectileScreenBoundarySystem>();world.SetTime(new TimeData(0,1f/60));
            for(int frame=0;frame<2;frame++)
            {
                for(int i=0;i<count;i++)if(i%11!=0)Reference(ref expected[i],poses[i],data[i],ref resolutions[i],i%5==0,bodies[i],i%17==0,i%3==0,camera);
                system.UpdatePreview(camera);
                for(int i=0;i<count;i++)
                {
                    var actual=manager.GetComponentData<EnemyProjectileScreenState>(entities[i]);var resolution=manager.GetComponentData<EnemyProjectileResolution>(entities[i]);
                    if(actual.Entered!=expected[i].Entered||math.any(actual.Previous!=expected[i].Previous)||resolution.Kind!=resolutions[i].Kind)
                        {
                        EnemyEmissionOriginSettings.TryGetGameplayBounds(camera,poses[i].Position.z,out var debugBounds);
                        double edge=(double)debugBounds.xMax+expected[i].Settings.BoundaryOffset;
                        throw new Exception($"Boundary differs: perspective={perspective}, tilted={tilted}, frame={frame}, index={i}, entered={actual.Entered}/{expected[i].Entered}, resolution={resolution.Kind}/{resolutions[i].Kind}; x={poses[i].Position.x:R}, max={debugBounds.xMax:R}, offset={expected[i].Settings.BoundaryOffset:R}, floatGreater={poses[i].Position.x>(float)edge}, doubleGreater={(double)poses[i].Position.x>edge}, bounce={expected[i].Settings.BounceEdges}, y={poses[i].Position.y:R}");
                    }
                }
            }
            return new{perspective,tilted,entities=count,frames=2,matched=true};
        }
        finally{camera.targetTexture=null;Object.DestroyImmediate(rt);Object.DestroyImmediate(go);}
    }
    static void Reference(ref EnemyProjectileScreenState screen,in LocalTransform pose,in EnemyProjectileStaticData data,ref EnemyProjectileResolution resolution,bool composite,EnemyCompositeBounds compositeBounds,bool hold,bool bounceEnabled,Camera camera)
    {
            if (!screen.Settings.DestroyOutsideScreen || resolution.Kind != EnemyProjectileResolutionKind.None) return;
            float3 position = pose.Position;
            bool available=EnemyEmissionOriginSettings.TryGetGameplayBounds(camera, position.z, out Rect bounds);
            if (!available) return;
            float2 current = position.xy;
            float2 entryMin = new float2(bounds.xMin,bounds.yMin), entryMax = new float2(bounds.xMax,bounds.yMax);
            if(composite)
            {
                var body=compositeBounds;
                entryMin -= body.Max-current; entryMax -= body.Min-current;
            }
            if (screen.Entered == 0 && IntersectsExpandedBounds(
                screen.Previous, current, entryMin, entryMax, 0f))
                screen.Entered = 1;
            screen.Previous = current;
            if (screen.Entered == 0 || hold) return;
            float offset = screen.Settings.OffsetMode == EnemyProjectileBoundaryOffsetMode.Custom
                ? screen.Settings.BoundaryOffset : math.abs(data.Radius * pose.Scale);
            float2 bodyMin=current,bodyMax=current;
            if(composite)
            {
                var body=compositeBounds;
                bool custom=screen.Settings.OffsetMode==EnemyProjectileBoundaryOffsetMode.Custom;
                bodyMin=custom?body.CenterMin:body.Min; bodyMax=custom?body.CenterMax:body.Max;
                if(!custom)offset=0;
            }
            var bounce = screen.Settings.BounceOnScreenBounds && screen.Settings.CanBounce(screen.CompletedBounces)
                && bounceEnabled
                ? screen.Settings.BounceEdges : EnemyChildAttackBoundaries.None;
            if ((bounce & EnemyChildAttackBoundaries.Left) == 0 && bodyMax.x < bounds.xMin - offset
                || (bounce & EnemyChildAttackBoundaries.Right) == 0 && bodyMin.x > bounds.xMax + offset
                || (bounce & EnemyChildAttackBoundaries.Bottom) == 0 && bodyMax.y < bounds.yMin - offset
                || (bounce & EnemyChildAttackBoundaries.Top) == 0 && bodyMin.y > bounds.yMax + offset)
                resolution = new EnemyProjectileResolution { Kind = EnemyProjectileResolutionKind.Expired };
    }
    private static bool IntersectsExpandedBounds(
        float2 start,
        float2 end,
        float2 min,
        float2 max,
        float radius)
    {
        min -= radius;
        max += radius;

        float2 direction = end - start;
        float entry = 0f;
        float exit = 1f;
        if (!IntersectsAxis(start.x, direction.x, min.x, max.x, ref entry, ref exit)
            || !IntersectsAxis(
                start.y,
                direction.y,
                min.y,
                max.y,
                ref entry,
                ref exit))
        {
            return false;
        }

        return entry <= exit && exit >= 0f && entry <= 1f;
    }

    private static bool IntersectsAxis(
        float start,
        float direction,
        float minimum,
        float maximum,
        ref float entry,
        ref float exit)
    {
        if (direction == 0f)
            return start >= minimum && start <= maximum;

        // Small non-zero movement can still cross a surface. Divide directly so
        // a tiny direction does not overflow an intermediate reciprocal.
        float first = (minimum - start) / direction;
        float second = (maximum - start) / direction;
        if (first > second)
        {
            float swap = first;
            first = second;
            second = swap;
        }

        entry = math.max(entry, first);
        exit = math.min(exit, second);
        return entry <= exit;
    }

    public static object TrailBounds()
    {
        var catalog=AssetDatabase.LoadAssetAtPath<PixelTrailCatalog>("Assets/Config/PixelTrails/Craft/TrailCatalog.asset");
        var preview=EditorSceneManager.NewPreviewScene();int checks=0;
        try
        {
            foreach(string id in new[]{"dense","vortex","electric"})
            {
                var profile=catalog.Find(id).profile;var go=new GameObject("Trail bounds regression");UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go,preview);
                go.transform.SetPositionAndRotation(new Vector3(3,-2,.4f),Quaternion.Euler(0,0,30));go.transform.localScale=new Vector3(1.5f,.7f,1);
                var renderer=go.AddComponent<PixelTrailRenderer>();renderer.Initialize(profile);var palette=renderer.RuntimePalette;
                foreach(int count in new[]{64,6,0,32})
                {
                    var buffer=new PixelTrailBuffer(64);buffer.ConfigureMotion(profile);buffer.BeginEmission(Vector2.down,Vector2.zero);
                    for(uint i=1;i<=count;i++)buffer.EmitParticle(new Vector2((i%8)*.035f,(i/8)*.035f),Vector2.right,1,0,i);
                    renderer.Draw(buffer,profile,.3f);var mesh=go.GetComponent<MeshFilter>().sharedMesh;var bounds=mesh.bounds;bounds.Expand(.0001f);
                    foreach(var vertex in mesh.vertices){if(!bounds.Contains(vertex))throw new Exception("Mesh bounds miss a rendered vertex");checks++;}
                    if(!ReferenceEquals(palette,renderer.RuntimePalette))throw new Exception("Drawing recreated the immutable palette");
                    if(go.GetComponent<MeshRenderer>().sharedMaterial!=profile.material)throw new Exception("Drawing replaced the shared material");
                }
                Object.DestroyImmediate(go);
            }
            return new{checks,palettesReused=true,sharedMaterialsRetained=true};
        }
        finally{EditorSceneManager.ClosePreviewScene(preview);}
    }
    public static object StatRowsInPlay()
    {
        if(!Application.isPlaying)throw new Exception("Play Mode required");
        var root=new GameObject("Stat row lifecycle regression",typeof(RectTransform),typeof(Canvas));
        var meta=AssetDatabase.LoadAssetAtPath<ShipMetaConfig>("Assets/Prefub/Data/ShipMeta/ArkanoidMeta.asset");
        var replacement=Object.Instantiate(meta);
        try
        {
            var panel=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefub/UI/Stats/StatBlocksPanel.prefab"),root.transform);
            ((RectTransform)panel.transform).sizeDelta=new Vector2(640,1200);var stats=panel.GetComponent<StatBlocksView>();stats.Show(meta);
            var field=typeof(StatBlocksView).GetField("generatedRows",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
            var rows=((List<GameObject>)field.GetValue(stats)).ToArray();int cells=stats.CellCount;
            if(rows.Length==0||cells==0)throw new Exception("No real stat UI rows configured");
            for(int i=0;i<20;i++){panel.SetActive(false);panel.SetActive(true);var current=(List<GameObject>)field.GetValue(stats);if(!rows.SequenceEqual(current))throw new Exception("Unchanged UI recreated rows");}
            stats.Show(replacement);
            if(rows.SequenceEqual((List<GameObject>)field.GetValue(stats)))throw new Exception("Changing meta did not rebuild its rows");
            return new{reopens=20,rowsReused=rows.Length,cells,metaChangeRebuilt=true};
        }
        finally{Object.DestroyImmediate(root);Object.DestroyImmediate(replacement);}
    }

}

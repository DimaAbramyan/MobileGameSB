#if UNITY_EDITOR
using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
public sealed partial class PixelTrailShipPlayModeTests
{
    [UnityTest] public IEnumerator SpawnAreaWorksOnRotatedEngineWithoutChangingRateOrMountPose()
    {
        yield return Setup();
        Set(firstProfile,"overrideEmissionSpawnWidth",true);Set(firstProfile,"emissionSpawnWidth",.2f);
        var mounts=(Array)Read(firstController,"Mounts");Set(mounts.GetValue(0),"intensityMultiplier",0f);
        var point=Field<Transform>(mounts.GetValue(1),"point");point.localRotation=Quaternion.Euler(0,0,37);Vector3 position=point.localPosition;
        Set(Read(firstController,"GlobalTrailSettings"),"trailWidthMultiplier",1.5f);Call(firstController,"RefreshTrailSettings");
        var emitters=first.GetComponentsInChildren(T("PixelTrailEmitter"),true);var system=Field<object>(emitters[1],"system");var buffer=Read(system,"Buffer");
        yield return new WaitForSeconds(.08f);long born=(long)Read(emitters[1],"TotalEmitted");float start=Time.time;
        yield return new WaitForSeconds(.3f);float elapsed=Time.time-start;
        Assert.That((long)Read(emitters[1],"TotalEmitted")-born,Is.EqualTo(80*elapsed).Within(3));
        Vector2 side=point.right;float min=1,max=-1;
        for(int i=0;i<(int)Read(buffer,"Count");i++)
        {
            float x=Vector2.Dot(Field<Vector2>(Cell(buffer,i),"InitialPosition")-(Vector2)point.position,side);min=Mathf.Min(min,x);max=Mathf.Max(max,x);
        }
        Assert.That(min,Is.LessThan(-.1f));Assert.That(max,Is.GreaterThan(.1f));
        Assert.That(point.localPosition,Is.EqualTo(position));Assert.That(point.localEulerAngles.z,Is.EqualTo(37).Within(.001f));
        Assert.That(Field<object>(emitters[0],"system"),Is.SameAs(system));
    }
}
#endif

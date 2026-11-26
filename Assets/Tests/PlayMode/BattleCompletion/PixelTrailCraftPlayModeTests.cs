#if UNITY_EDITOR
using System;
using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

public sealed partial class PixelTrailShipPlayModeTests
{
    [UnityTest]
    public IEnumerator CraftChoiceSharesEnginesPreservesMountsAndSurvivesNoneAndInactiveChanges()
    {
        yield return Setup();
        var catalog = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Config/PixelTrails/Craft/TrailCatalog.asset");
        var mounts = (Array)Read(firstController, "Mounts");
        var point = Field<Transform>(mounts.GetValue(0), "point");
        var local = point.localPosition;
        var rotation = point.localRotation;
        var authoredProfile = Field<object>(mounts.GetValue(0), "profile");
        var settings = Activator.CreateInstance(T("ShipTrailSettings"));
        Set(settings, "styleId", "dense");
        Set(settings, "baseColor", Color.blue);
        Call(firstController, "ApplyTrail", catalog, settings);
        var sources = first.GetComponentsInChildren(T("PixelTrailEmitter"), true);
        var group = Field<Component>(sources[0], "system");
        Assert.That(Field<Component>(sources[1], "system"), Is.SameAs(group));
        Assert.That(group.GetComponent<MeshFilter>().sharedMesh, Is.Not.Null);
        yield return new WaitForSeconds(.12f);
        int particles = (int)Read(Read(group, "Buffer"), "Count");
        Assert.That(particles, Is.GreaterThan(0));
        Set(settings, "styleId", "none");
        Call(firstController, "ApplyTrail", catalog, settings);
        Assert.That(Field<Component>(sources[0], "system"), Is.Null);
        Assert.That((int)Read(Read(group, "Buffer"), "Count"), Is.EqualTo(particles), "Gameplay residual particles keep their lifetime.");
        first.gameObject.SetActive(false);
        Set(settings, "styleId", "vortex");
        Call(firstController, "ApplyTrail", catalog, settings);
        first.gameObject.SetActive(true);
        yield return null;
        var vortex = Field<Component>(sources[0], "system");
        Assert.That(vortex, Is.Not.Null);
        Assert.That(Field<Component>(sources[1], "system"), Is.SameAs(vortex));
        Assert.That(Read(vortex, "Profile"), Is.SameAs(GetProfile(catalog, "vortex")));
        Call(selection, "SwitchShip");
        Assert.That(Field<bool>(sources[0], "emitting"), Is.False);
        Call(selection, "SwitchShip");
        Assert.That(Field<bool>(sources[0], "emitting"), Is.True);
        Assert.That(first.GetComponentsInChildren(T("PixelTrailEmitter"), true).Length, Is.EqualTo(2));
        Assert.That(point.localPosition, Is.EqualTo(local));
        Assert.That(point.localRotation, Is.EqualTo(rotation));
        Assert.That(Field<object>(mounts.GetValue(0), "profile"), Is.SameAs(authoredProfile));
    }

    private static object GetProfile(object catalog, string id)
        => Field<object>(Call(catalog, "Find", id), "profile");
}
#endif

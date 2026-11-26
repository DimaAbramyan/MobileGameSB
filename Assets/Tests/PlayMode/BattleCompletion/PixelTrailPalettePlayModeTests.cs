#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed partial class PixelTrailShipPlayModeTests
{
    [UnityTest] public IEnumerator PaletteMigrationKeepsOldParticlesSharesColorsAndRetiresEmptyGroups()
    {
        yield return Setup();
        var old = SystemFor(); var oldBuffer = Buffer();
        var rendererType = T("PixelTrailRenderer");
        var oldPalette = Read(old.GetComponent(rendererType), "RuntimePalette");
        Set(firstProfile, "paletteMode", System.Enum.Parse(T("PixelTrailPaletteMode"), "Generated"));
        Call(firstController,"SetBaseColor", Color.red);
        var sources = first.GetComponentsInChildren(T("PixelTrailEmitter"));
        var red = Field<Component>(sources[0], "system");
        Assert.That(Field<Component>(sources[1],"system"), Is.SameAs(red));
        Assert.That(red, Is.Not.SameAs(old));
        Assert.That(Read(old.GetComponent(rendererType),"RuntimePalette"), Is.SameAs(oldPalette));
        Assert.That((int)Read(oldBuffer,"Count"),Is.GreaterThan(0));
        Call(firstController,"SetBaseColor",Color.red);
        Assert.That(Field<Component>(sources[0],"system"),Is.SameAs(red));
        Time.timeScale=0;
        Call(firstController,"SetSourceBaseColor",1,Color.blue);
        var blue=Field<Component>(sources[1],"system");Assert.That(blue,Is.Not.SameAs(red));
        Assert.That(red.GetComponent<MeshRenderer>().sharedMaterial,Is.SameAs(blue.GetComponent<MeshRenderer>().sharedMaterial));
        yield return new WaitForSecondsRealtime(.05f);
        Assert.That(Read(blue,"Buffer"),Is.Not.Null);
        Time.timeScale=1;yield return new WaitForSeconds(.1f);
        Assert.That((long)Read(Read(blue,"Buffer"),"TotalEmitted"),Is.GreaterThan(0));
        Call(firstController,"SetBaseColor",Color.green);Call(selection,"SwitchShip");
        Assert.That(Read(player,"CurrentShip"),Is.SameAs(second));
        yield return new WaitForSeconds(1.35f);
        Assert.That(red==null&&blue==null,Is.True,"Unreferenced groups drain then destroy their Mesh");
    }
}
#endif

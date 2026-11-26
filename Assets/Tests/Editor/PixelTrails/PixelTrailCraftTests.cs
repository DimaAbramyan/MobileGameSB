using System;using System.IO;using System.Reflection;using NUnit.Framework;using UnityEngine;using UnityEditor;
public sealed class PixelTrailCraftTests
{
 static Type T(string n)=>Type.GetType(n+", Assembly-CSharp",true);
 static object Call(object o,string name,params object[] a)=>o.GetType().GetMethod(name).Invoke(o,a);
 [Test] public void PerHullTrailRoundTripsThroughExistingSaveManagerAndCopiesAreIndependent()
 {
  string root=Path.Combine(Application.dataPath,"../AgentArtifacts/Stage7Tests",Guid.NewGuid().ToString("N"));var manager=Activator.CreateInstance(T("SaveManager"),root);
  Assert.That(Call(manager,"ReadHullTrail","test-a"),Is.Null);
  var s=Activator.CreateInstance(T("ShipTrailSettings"));s.GetType().GetField("styleId").SetValue(s,"vortex");s.GetType().GetField("baseColor").SetValue(s,Color.blue);
  Assert.That(Call(manager,"SetHullTrail","test-a",s),Is.EqualTo(true));
  var copy=Call(manager,"ReadHullTrail","test-a");copy.GetType().GetField("styleId").SetValue(copy,"none");
  var reloaded=Activator.CreateInstance(T("SaveManager"),root);var actual=Call(reloaded,"ReadHullTrail","test-a");
  Assert.That(actual.GetType().GetField("styleId").GetValue(actual),Is.EqualTo("vortex"));Assert.That(Call(reloaded,"ReadHullTrail","test-b"),Is.Null);
  Assert.That(actual.GetType().GetField("baseColor").GetValue(actual),Is.EqualTo(Color.blue));
 }
 [Test] public void CatalogHasTenStableAvailableStylesAndGeneratedProfiles()
 {
  var p=AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Config/PixelTrails/Craft/TrailCatalog.asset");Assert.That(p,Is.Not.Null);
  var entries=(Array)p.GetType().GetField("styles").GetValue(p);Assert.That(entries.Length,Is.EqualTo(10));
  string[] ids={"none","dense","expanding","breakup","vortex","electric","crystal","digital","glitch","ghost"};for(int i=0;i<ids.Length;i++){var style=entries.GetValue(i);Assert.That(style.GetType().GetField("id").GetValue(style),Is.EqualTo(ids[i]));var profile=style.GetType().GetField("profile").GetValue(style);if(i==0)Assert.That(profile,Is.Null);else Assert.That(profile.GetType().GetField("paletteMode").GetValue(profile).ToString(),Is.EqualTo("Generated"));}
 }
 [Test] public void OldCraftDefaultsToNoneAndNonePreservesColor()
 {
  var ship=JsonUtility.FromJson("{\"shipId\":1,\"shipName\":\"old\"}",T("SaveShip"));var settings=ship.GetType().GetField("trail").GetValue(ship)??Activator.CreateInstance(T("ShipTrailSettings"));
  Assert.That(settings.GetType().GetField("styleId").GetValue(settings),Is.EqualTo("none"));settings.GetType().GetField("baseColor").SetValue(settings,Color.green);var copy=Call(settings,"Copy");Assert.That(copy.GetType().GetField("baseColor").GetValue(copy),Is.EqualTo(Color.green));
 }
}

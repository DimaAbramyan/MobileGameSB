using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class HangarDescriptionEditorTests
{
 const BindingFlags F=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
 static Type T(string n)=>Type.GetType(n+", Assembly-CSharp",true);
 static object Call(object o,string m,params object[] a)=>o.GetType().GetMethod(m).Invoke(o,a);
 static object Read(object o,string p)=>o.GetType().GetProperty(p).GetValue(o);
 static object Field(object o,string f)=>o.GetType().GetField(f,F).GetValue(o);
 static void Set(object o,string f,object v)=>o.GetType().GetField(f,F).SetValue(o,v);
 static object Mode(string value)=>Enum.Parse(T("StatPresentationMode"),value);
 static object Layout(object meta,string mode)=>T("StatPresentation").GetMethod("Layout").Invoke(null,new[]{meta,Mode(mode)});
 static object Definition(object meta,int level=0)=>((IEnumerable)T("StatCatalogBuilder").GetMethod("Build").Invoke(null,new object[]{meta,level}).GetType().GetField("Values").GetValue(T("StatCatalogBuilder").GetMethod("Build").Invoke(null,new object[]{meta,level}))).Cast<object>().First(d=>(string)Field(d,"Property")=="Damage");
 static object Cell(object d)
 {
  var c=Activator.CreateInstance(T("StatDisplayCell"));Set(c,"useBinding",true);Set(c,"sourcePath",Field(d,"SourcePath"));Set(c,"statId",Field(d,"Id"));Set(c,"sourceAsset",Field(d,"SourceAsset"));return c;
 }
 static void Add(object settings,object cell){var row=Activator.CreateInstance(T("StatDisplayRow"));((IList)Field(row,"cells")).Add(cell);((IList)Field(Field(settings,"baseStats"),"rows")).Add(row);}
 ScriptableObject meta;
 [SetUp] public void Setup(){meta=ScriptableObject.CreateInstance(T("WeaponMetaConfig"));}
 [TearDown] public void Cleanup()=>UnityEngine.Object.DestroyImmediate(meta);
 [Test] public void OldMetaUsesLegacyDataUntilSummaryOverrideIsEnabled()
 {
  Assert.That(Layout(meta,"Summary"),Is.SameAs(Read(meta,"StatDisplay")));
  var brief=Read(meta,"Summary");Set(brief,"overrideExisting",true);
  Assert.That(Layout(meta,"Summary"),Is.SameAs(Field(brief,"stats")));
  Assert.That(Layout(meta,"DetailedGeneral"),Is.SameAs(Read(meta,"StatDisplay")));
  Assert.That(Layout(meta,"DetailedActive"),Is.Null);
 }
 [Test] public void SummaryAndDetailedReadTheSameUpgradedValues()
 {
  Call(meta,"SetMaxLevels",3);
  for(int i=0;i<3;i++) Set(Read(Call(meta,"GetLevel",i),"BasicStats"),"damage",10f+i*5);
  var brief=Read(meta,"Summary");Set(brief,"overrideExisting",true);
  Add(Field(brief,"stats"),Cell(Definition(meta)));Add(Read(meta,"StatDisplay"),Cell(Definition(meta)));
  for(int level=0;level<3;level++)
  {
   object d=Definition(meta,level);var read=d.GetType().GetMethod("Read").Invoke(d,new object[]{null});
   Assert.That(Convert.ToSingle(Field(read,"Value")),Is.EqualTo(10+level*5));
   foreach(string mode in new[]{"Summary","DetailedGeneral"})
   {var row=((IList)Field(Field(Layout(meta,mode),"baseStats"),"rows"))[0];var cell=((IList)Field(row,"cells"))[0];Assert.That(Field(cell,"statId"),Is.EqualTo(Field(d,"Id")));}
  }
 }
 [Test] public void ShipSectionsAreIndependentAndFallbackUsesInlineBindings()
 {
  var ship=ScriptableObject.CreateInstance(T("ShipMetaConfig"));
  try
  {
   var settings=Read(ship,"DetailedStats");Set(settings,"overrideExisting",true);
   Assert.That(Layout(ship,"DetailedPassive"),Is.SameAs(Field(settings,"passive")));
   Assert.That(Layout(ship,"DetailedActive"),Is.SameAs(Field(settings,"active")));
   Assert.That(Layout(ship,"DetailedGeneral"),Is.SameAs(Field(settings,"general")));
  }
  finally{UnityEngine.Object.DestroyImmediate(ship);}
 }
 [Test] public void UnavailableOptionalBindingDoesNotCreateAnEmptyCard()
 {
  var brief=Read(meta,"Summary");Set(brief,"overrideExisting",true);var cell=Activator.CreateInstance(T("StatDisplayCell"));Set(cell,"useBinding",true);Set(cell,"statId","missing");Add(Field(brief,"stats"),cell);
  var root=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefub/UI/Stats/StatBlocksPanel.prefab"));
  try{var view=root.GetComponent(T("StatBlocksView"));Set(view,"presentation",Mode("Summary"));Call(view,"Preview",meta,0);Assert.That(Read(view,"CellCount"),Is.EqualTo(0));}
  finally{UnityEngine.Object.DestroyImmediate(root);}
 }
 [Test] public void ConfiguredRowsWrapToAvailableWidth()
 {
  var brief=Read(meta,"Summary");Set(brief,"overrideExisting",true);var row=Activator.CreateInstance(T("StatDisplayRow"));
  for(int i=0;i<7;i++)((IList)Field(row,"cells")).Add(Cell(Definition(meta)));
  ((IList)Field(Field(Field(brief,"stats"),"baseStats"),"rows")).Add(row);
  var root=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefub/UI/Stats/StatBlocksPanel.prefab"));
  try
  {
   ((RectTransform)root.transform).sizeDelta=new Vector2(400,0);var view=root.GetComponent(T("StatBlocksView"));Set(view,"presentation",Mode("Summary"));Set(view,"responsiveRows",true);Set(view,"minimumCardWidth",180f);
   Call(view,"Preview",meta,0);var cards=root.GetComponentsInChildren(T("StatBox"));Assert.That(cards.Length,Is.EqualTo(7));Assert.That(cards.Select(c=>c.transform.parent).Distinct().Count(),Is.EqualTo(4));
  }
  finally{UnityEngine.Object.DestroyImmediate(root);}
 }
 [Test] public void SmartDescriptionsUseTypedValuesAtCurrentLevel()
 {
  var description=Read(meta,"Description");Set(description,"text","Damage {stat1:N1}");var insertion=Activator.CreateInstance(T("StatDescriptionInsertion"));Set(insertion,"token","stat1");Set(insertion,"binding",Cell(Definition(meta)));((IList)Field(description,"insertions")).Add(insertion);
  var catalog=T("StatCatalogBuilder").GetMethod("Build").Invoke(null,new object[]{meta,0});var smart=Activator.CreateInstance(T("StatSmartDescription"));Call(smart,"Compile","Damage {stat1:N1}",description,catalog);
  Assert.That(Call(smart,"Render",null,System.Globalization.CultureInfo.GetCultureInfo("en-US")),Is.EqualTo("Damage 1.0"));
  Assert.That(Call(smart,"Render",null,System.Globalization.CultureInfo.GetCultureInfo("ru-RU")),Is.EqualTo("Damage 1,0"));
 }
 [Test] public void WeaponOverviewUsesExplicitLayoutThenSummaryThenLegacy()
 {
  Assert.That(Layout(meta,"DetailedOverview"),Is.SameAs(Read(meta,"StatDisplay")));
  var brief=Read(meta,"Summary");Set(brief,"overrideExisting",true);
  Assert.That(Layout(meta,"DetailedOverview"),Is.SameAs(Field(brief,"stats")));
  Set(meta,"overrideDetailedOverview",true);
  Assert.That(Layout(meta,"DetailedOverview"),Is.SameAs(Read(meta,"DetailedOverviewStats")));
  Assert.That(Layout(meta,"DetailedGeneral"),Is.SameAs(Read(meta,"StatDisplay")));
  Assert.That(Convert.ToInt32(Mode("DetailedActive")),Is.EqualTo(6),"Serialized enum indices must remain stable");
 }
 [Test] public void DetailedPortraitUsesOverrideThenExistingIcon()
 {
  var data=ScriptableObject.CreateInstance(T("WeaponData"));var content=ScriptableObject.CreateInstance(T("WeaponContentDefinition"));
  var texture=new Texture2D(2,2);var icon=Sprite.Create(texture,new Rect(0,0,2,2),Vector2.zero);var portrait=Sprite.Create(texture,new Rect(0,0,1,1),Vector2.zero);
  try
  {
   data.GetType().GetFields(F).First(f=>f.FieldType==meta.GetType()).SetValue(data,meta);Set(content,"data",data);
   // CraftContentDefinition owns the legacy icon.
   content.GetType().BaseType.GetField("icon",F).SetValue(content,icon);
   var method=T("StatPresentation").GetMethod("Portrait");
   Assert.That(method.Invoke(null,new object[]{content}),Is.SameAs(icon));
   Set(meta,"detailedPortraitSprite",portrait);Assert.That(method.Invoke(null,new object[]{content}),Is.SameAs(portrait));
   Set(meta,"detailedPortraitSprite",null);Assert.That(method.Invoke(null,new object[]{content}),Is.SameAs(icon));
  }
  finally{UnityEngine.Object.DestroyImmediate(content);UnityEngine.Object.DestroyImmediate(data);UnityEngine.Object.DestroyImmediate(icon);UnityEngine.Object.DestroyImmediate(portrait);UnityEngine.Object.DestroyImmediate(texture);}
 }
 [TestCase(400f,false)] [TestCase(900f,true)]
 public void OverviewFitsNarrowAndWideLayouts(float width,bool sideBySide)
 {
  var root=new GameObject("Overview test",typeof(RectTransform));var stats=new GameObject("Stats",typeof(RectTransform),typeof(UnityEngine.UI.LayoutElement));var portrait=new GameObject("Portrait",typeof(RectTransform));
  try
  {
   var rect=(RectTransform)root.transform;rect.sizeDelta=new Vector2(width,800);
   stats.transform.SetParent(rect,false);portrait.transform.SetParent(rect,false);stats.GetComponent<UnityEngine.UI.LayoutElement>().preferredHeight=320;
   var layout=(UnityEngine.UI.LayoutGroup)root.AddComponent(T("HangarOverviewLayout"));
   layout.CalculateLayoutInputHorizontal();layout.SetLayoutHorizontal();layout.CalculateLayoutInputVertical();layout.SetLayoutVertical();
   var s=(RectTransform)stats.transform;var p=(RectTransform)portrait.transform;
   Assert.That(s.rect.width,Is.GreaterThan(150));Assert.That(p.rect.width,Is.GreaterThan(0));
   if(sideBySide){Assert.That(p.anchoredPosition.x,Is.GreaterThan(s.rect.width));Assert.That(p.anchoredPosition.y+p.rect.height*p.pivot.y,Is.EqualTo(s.anchoredPosition.y+s.rect.height*s.pivot.y));}
   else{Assert.That(p.anchoredPosition.y,Is.LessThan(s.anchoredPosition.y-320));Assert.That(p.rect.width,Is.EqualTo(width));}
  }
  finally{UnityEngine.Object.DestroyImmediate(root);}
 }
}

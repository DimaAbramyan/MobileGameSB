#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Localization.Settings;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed partial class HangarDescriptionPlayTests
{
 const BindingFlags F=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
 static Type T(string n)=>Type.GetType(n+", Assembly-CSharp",true);
 static object Call(object o,string m,params object[] a)=>o.GetType().GetMethod(m,F).Invoke(o,a);
 static object Read(object o,string p)=>o.GetType().GetProperty(p).GetValue(o);
 static object Field(object o,string p)=>o.GetType().GetField(p,F).GetValue(o);
 static void Set(object o,string name,object value)
 {for(var type=o.GetType();type!=null;type=type.BaseType){var f=type.GetField(name,F);if(f!=null){f.SetValue(o,value);return;}}throw new MissingFieldException(name);}
 GameObject canvasObject, eventObject; Component window; Button underneath; int clicks; readonly List<ScriptableObject> assets=new();
 ScriptableObject content,meta;
 [UnitySetUp] public IEnumerator Setup()
 {
  yield return LocalizationSettings.InitializationOperation;
  canvasObject=new GameObject("Description test canvas",typeof(RectTransform),typeof(Canvas),typeof(GraphicRaycaster));
  var canvas=canvasObject.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=10000;
  if(EventSystem.current==null)eventObject=new GameObject("Test EventSystem",typeof(EventSystem),typeof(StandaloneInputModule));
  var button=new GameObject("Under modal",typeof(RectTransform),typeof(Image),typeof(Button));button.transform.SetParent(canvasObject.transform,false);
  var rect=(RectTransform)button.transform;rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;rect.sizeDelta=Vector2.zero;
  underneath=button.GetComponent<Button>();underneath.onClick.AddListener(()=>clicks++);
  yield return null;
 }
 ScriptableObject New(string type){var asset=ScriptableObject.CreateInstance(T(type));assets.Add(asset);return asset;}
 void Item(bool ship=false,bool longText=false)
 {
  meta=New(ship?"ShipMetaConfig":"WeaponMetaConfig");var data=New(ship?"ShipData":"WeaponData");
  data.GetType().GetFields(F).First(f=>f.FieldType==meta.GetType()).SetValue(data,meta);
  content=New(ship?"HullContentDefinition":"WeaponContentDefinition");Set(content,"data",data);Set(content,"displayName","Test Item");Set(content,"maxUpgradeLevel",2);
  if(!ship)
  {
   var description=Read(meta,"Description");
   description.GetType().GetField("text").SetValue(description,longText?string.Join("\n",Enumerable.Repeat("Long item description for scrolling.",150)):"Weapon description");
  }
  var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefub/UI/Stats/"+(ship?"Ship":"Weapon")+"DetailedDescription.prefab");
  var go=UnityEngine.Object.Instantiate(prefab,canvasObject.transform);window=go.GetComponent(T("HangarDetailedDescription"));
  var r=(RectTransform)go.transform;r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;r.offsetMin=r.offsetMax=Vector2.zero;
 }
 void Open()=>Call(window,"Open",content,null,null);
 IEnumerator WaitForText(string expected)
 {
  float deadline=Time.realtimeSinceStartup+3;
  while(Time.realtimeSinceStartup<deadline&&!window.GetComponentsInChildren<TMP_Text>().Any(t=>t.text.Contains(expected)))yield return null;
  Assert.That(window.GetComponentsInChildren<TMP_Text>().Any(t=>t.text.Contains(expected)),Is.True,
   "Expected localized text '"+expected+"'; actual: "+string.Join(" | ",window.GetComponentsInChildren<TMP_Text>().Select(t=>t.text)));
 }
 [UnityTearDown] public IEnumerator Cleanup()
 {
  if(canvasObject!=null)UnityEngine.Object.Destroy(canvasObject);
  if(eventObject!=null)UnityEngine.Object.Destroy(eventObject);
  foreach(var a in assets)UnityEngine.Object.Destroy(a);assets.Clear();yield return null;
 }
 [UnityTest] public IEnumerator TapAnywhereBlocksUnderlyingButtonAndRestoresFocus()
 {
  Item();EventSystem.current.SetSelectedGameObject(underneath.gameObject);
  foreach(var position in new[]{new Vector2(Screen.width*.5f,Screen.height*.5f),new Vector2(4,4),new Vector2(Screen.width*.5f,Screen.height-150)})
  {
   Open();yield return null;Canvas.ForceUpdateCanvases();
   var data=new PointerEventData(EventSystem.current){pointerId=-1,position=position,button=PointerEventData.InputButton.Left};
   var rays=new List<RaycastResult>();EventSystem.current.RaycastAll(data,rays);
   Assert.That(rays.Count,Is.GreaterThan(0));Assert.That(rays[0].gameObject.transform.IsChildOf(window.transform)||rays[0].gameObject==window.gameObject,Is.True);
   var press=ExecuteEvents.ExecuteHierarchy(rays[0].gameObject,data,ExecuteEvents.pointerDownHandler);
   ExecuteEvents.Execute(press,data,ExecuteEvents.pointerUpHandler);
   Assert.That(window.gameObject.activeSelf,Is.False);Assert.That(clicks,Is.Zero);Assert.That(EventSystem.current.currentSelectedGameObject,Is.EqualTo(underneath.gameObject));
  }
 }
 [UnityTest] public IEnumerator ScrollDragDoesNotDismissAndCancelDoes()
 {
  Item(longText:true);Open();yield return null;yield return null;Canvas.ForceUpdateCanvases();
  var scroll=window.GetComponent(T("HangarTapScrollRect"));var sr=(ScrollRect)scroll;
  var data=new PointerEventData(EventSystem.current){pointerId=-1,position=new Vector2(Screen.width/2f,Screen.height/2f),button=PointerEventData.InputButton.Left};
  ExecuteEvents.Execute(window.gameObject,data,ExecuteEvents.pointerDownHandler);
  ExecuteEvents.Execute(window.gameObject,data,ExecuteEvents.initializePotentialDrag);
  ExecuteEvents.Execute(window.gameObject,data,ExecuteEvents.beginDragHandler);
  Vector2 before=sr.content.anchoredPosition;data.position+=Vector2.up*300;data.dragging=true;
  ExecuteEvents.Execute(window.gameObject,data,ExecuteEvents.dragHandler);ExecuteEvents.Execute(window.gameObject,data,ExecuteEvents.pointerUpHandler);
  ExecuteEvents.Execute(window.gameObject,data,ExecuteEvents.endDragHandler);
  Assert.That(window.gameObject.activeSelf,Is.True);Assert.That(sr.content.anchoredPosition,Is.Not.EqualTo(before));
  ExecuteEvents.Execute(window.gameObject,new BaseEventData(EventSystem.current),ExecuteEvents.cancelHandler);
  Assert.That(window.gameObject.activeSelf,Is.False);
 }
 [UnityTest] public IEnumerator HangarOpensCorrectPrefabWithoutChangingSelectionOrTab()
 {
  foreach(bool ship in new[]{true,false})
  {
   Item(ship);var root=new GameObject("Inactive hangar fixture");root.SetActive(false);
   var hangar=root.AddComponent(T("HangarCatalogController"));Set(hangar,"selectedContent",content);
   var tab=Enum.Parse(T("HangarCatalogTab"),ship?"Hulls":"Weapons");Set(hangar,"activeTab",tab);
   Set(hangar,ship?"shipDetailedDescription":"weaponDetailedDescription",window);
   Call(hangar,"OpenDetailedDescription");yield return null;
   Assert.That(Read(Read(window,"View"),"Content"),Is.SameAs(content));Assert.That(Read(hangar,"SelectedContent"),Is.SameAs(content));Assert.That(Read(hangar,"ActiveTab"),Is.EqualTo(tab));
   Assert.That(window.GetComponentsInChildren(T("StatDescriptionView"),true).Length,Is.EqualTo(ship?2:1));
   Call(window,"Close");UnityEngine.Object.Destroy(root);
  }
 }
 [UnityTest] public IEnumerator SummaryClickOpensAndDraggingDoesNot()
 {
  Item();var root=new GameObject("Inactive hangar fixture");root.SetActive(false);var hangar=root.AddComponent(T("HangarCatalogController"));Set(hangar,"selectedContent",content);Set(hangar,"weaponDetailedDescription",window);
  var summary=new GameObject("Summary area");var handler=summary.AddComponent(T("HangarSummaryInteraction"));Set(handler,"hangar",hangar);
  var data=new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Left,dragging=true};
  ExecuteEvents.Execute(summary,data,ExecuteEvents.pointerClickHandler);Assert.That(window.gameObject.activeSelf,Is.False);
  data.dragging=false;ExecuteEvents.Execute(summary,data,ExecuteEvents.pointerClickHandler);yield return null;Assert.That(window.gameObject.activeSelf,Is.True);
  Call(window,"Close");UnityEngine.Object.Destroy(summary);UnityEngine.Object.Destroy(root);
 }
 [UnityTest] public IEnumerator LocaleUpdatesOpenHeaderAndRepeatedOpenKeepsItem()
 {
  Item();var previous=LocalizationSettings.SelectedLocale;
  try
  {
   Open();yield return null;
   LocalizationSettings.SelectedLocale=LocalizationSettings.AvailableLocales.GetLocale("ru");yield return WaitForText("Уровень");
   Assert.That(window.GetComponentsInChildren<TMP_Text>().Any(t=>t.text.Contains("Уровень")),Is.True);
   LocalizationSettings.SelectedLocale=LocalizationSettings.AvailableLocales.GetLocale("en");yield return WaitForText("Level");
   Assert.That(window.GetComponentsInChildren<TMP_Text>().Any(t=>t.text.Contains("Level")),Is.True);
   Assert.That(Read(Read(window,"View"),"Content"),Is.SameAs(content));
   Call(window,"Close");Open();yield return null;Assert.That(Read(Read(window,"View"),"Content"),Is.SameAs(content));
  }
  finally{LocalizationSettings.SelectedLocale=previous;}
 }
 [UnityTest] public IEnumerator ShipUsesActiveThenPassiveAndNamesTextBeforeCards()
 {
  Item(true);Set(Read(meta,"ActiveAbilityDescription"),"text","Active description");Set(Read(meta,"PassiveAbilityDescription"),"text","Passive description");
  var previous=LocalizationSettings.SelectedLocale;
  try
  {
   LocalizationSettings.SelectedLocale=LocalizationSettings.AvailableLocales.GetLocale("en");Open();yield return WaitForText("active system");
   var view=Read(window,"View");var active=(GameObject)Field(view,"activeSection");var passive=(GameObject)Field(view,"passiveSection");
   Assert.That(active.activeSelf&&passive.activeSelf,Is.True);Assert.That(active.transform.GetSiblingIndex(),Is.LessThan(passive.transform.GetSiblingIndex()));
   foreach(string kind in new[]{"active","passive"})
   {
    var name=(TMP_Text)Field(view,kind+"AbilityNameText");var description=(Component)Field(view,kind+"Description");var cards=(Component)Field(view,kind+"Stats");
    Assert.That(name.text,Does.Contain("Test Item"));Assert.That(name.transform.GetSiblingIndex(),Is.LessThan(description.transform.GetSiblingIndex()));
    Assert.That(description.transform.GetSiblingIndex(),Is.LessThan(cards.transform.GetSiblingIndex()));
   }
   var activeName=(TMP_Text)Field(view,"activeAbilityNameText");Assert.That(activeName.text,Does.Contain("active system"));
   LocalizationSettings.SelectedLocale=LocalizationSettings.AvailableLocales.GetLocale("ru");yield return WaitForText("активная система");
   Assert.That(activeName.text,Does.Contain("активная система"));
  }
  finally{LocalizationSettings.SelectedLocale=previous;}
 }
 [UnityTest] public IEnumerator WeaponKeepsEffectTextBeforeFullCardsAndNoPassiveSection()
 {
  Item();Open();yield return null;var view=Read(window,"View");
  Assert.That(Field(view,"passiveSection"),Is.Null);Assert.That(Field(view,"passiveAbilityNameText"),Is.Null);
  var name=(TMP_Text)Field(view,"effectNameText");var text=(Component)Field(view,"weaponDescription");var full=(Component)Read(view,"GeneralStats");
  Assert.That(name.text,Is.EqualTo("Test Item"));Assert.That(name.transform.parent,Is.EqualTo(text.transform.parent));Assert.That(text.transform.parent,Is.EqualTo(full.transform.parent));
  Assert.That(name.transform.GetSiblingIndex(),Is.LessThan(text.transform.GetSiblingIndex()));Assert.That(text.transform.GetSiblingIndex(),Is.LessThan(full.transform.GetSiblingIndex()));
  Assert.That(Read(view,"OverviewStats"),Is.Not.Null);Assert.That(Read(view,"DisplayedPortrait"),Is.Null,"Missing optional artwork must be safe");
 }
 [UnityTest] public IEnumerator RebindingLevelUpdatesOverviewAndFullCardsFromSameCatalog()
 {
  Item();Call(meta,"SetMaxLevels",2);
  for(int level=0;level<2;level++)Set(Read(Call(meta,"GetLevel",level),"BasicStats"),"damage",12f+level*8);
  var catalog=T("StatCatalogBuilder").GetMethod("Build").Invoke(null,new object[]{meta,0});
  var definition=((IEnumerable)Field(catalog,"Values")).Cast<object>().First(d=>(string)Field(d,"Property")=="Damage");
  var cell=Activator.CreateInstance(T("StatDisplayCell"));Set(cell,"useBinding",true);Set(cell,"sourcePath",Field(definition,"SourcePath"));Set(cell,"statId",Field(definition,"Id"));Set(cell,"sourceAsset",Field(definition,"SourceAsset"));
  var row=Activator.CreateInstance(T("StatDisplayRow"));((IList)Field(row,"cells")).Add(cell);((IList)Field(Field(Read(meta,"StatDisplay"),"baseStats"),"rows")).Add(row);
  Open();yield return null;var view=Read(window,"View");
  for(int level=0;level<2;level++)
  {
   Call(view,"Bind",content,level,null);yield return null;
   foreach(string field in new[]{"GeneralStats","OverviewStats"})
   {
    var stats=(Component)Read(view,field);Assert.That(Read(stats,"CellCount"),Is.EqualTo(1));
    Assert.That(stats.GetComponentsInChildren<TMP_Text>().Any(t=>t.text==(level==0?"12":"20")),Is.True,field+" must reflect level "+level);
   }
  }
 }
}
#endif

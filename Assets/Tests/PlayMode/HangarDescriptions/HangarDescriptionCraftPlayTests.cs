#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.Localization.Settings;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed partial class HangarDescriptionPlayTests
{
 object Progress(out object save)
 {
  string root=System.IO.Path.GetFullPath("AgentArtifacts/CraftDescriptionTest-"+Guid.NewGuid().ToString("N"));
  save=Activator.CreateInstance(T("SaveManager"),root);
  var wallet=Activator.CreateInstance(T("PlayerResourceWallet"),New("ResourceCatalog"),save);
  var levels=Activator.CreateInstance(T("LevelProgressService"),save);
  var progress=Activator.CreateInstance(T("ContentProgressService"),levels,wallet,save);
  Set(progress,"loaded",true); // Isolated in-memory entries: never read/write the player's save.
  return progress;
 }
 Component CraftInfo(bool ship,object progress,out Component flow,out Component presenter,out Component click)
 {
  var context=new GameObject("Craft context");context.transform.SetParent(canvasObject.transform,false);
  presenter=context.AddComponent(T("ItemDetailedDescriptionPresenter"));Set(presenter,ship?"shipDescription":"weaponDescription",window);
  var draft=new GameObject("Inactive draft flow");draft.SetActive(false);draft.transform.SetParent(context.transform,false);flow=draft.AddComponent(T("CraftCreationFlowController"));
  var panel=new GameObject("Craft info",typeof(RectTransform),typeof(Image));panel.SetActive(false);panel.transform.SetParent(context.transform,false);
  var info=panel.AddComponent(T(ship?"HullSelectionInfoController":"WeaponSelectionInfoController"));
  Set(info,"craftCreationFlow",flow);Set(info,"detailedPresenter",presenter);Call(info,"SetProgressService",progress);
  panel.SetActive(true);click=panel.AddComponent(T("HangarSummaryInteraction"));
  ((UnityEvent)Field(click,"onOpen")).AddListener(()=>Call(info,"OpenDetailedDescription"));return info;
 }
 Component InspectCraft(Component info)
 {
  var go=new GameObject("Catalog entry");go.transform.SetParent(canvasObject.transform,false);
  var button=go.AddComponent(T("CraftUIButton"));Call(button,"SetContent",content);
  Call(info,"Preview",button,true);Call(info,"EndPreview",button,true);return button;
 }
 void ConfigureCraftDamage()
 {
  Call(meta,"SetMaxLevels",3);for(int i=0;i<3;i++)Set(Read(Call(meta,"GetLevel",i),"BasicStats"),"damage",12f+i*8);
  var catalog=T("StatCatalogBuilder").GetMethod("Build").Invoke(null,new object[]{meta,0});
  var d=((IEnumerable)Field(catalog,"Values")).Cast<object>().First(v=>(string)Field(v,"Property")=="Damage");
  var cell=Activator.CreateInstance(T("StatDisplayCell"));Set(cell,"useBinding",true);Set(cell,"sourcePath",Field(d,"SourcePath"));Set(cell,"statId",Field(d,"Id"));Set(cell,"sourceAsset",Field(d,"SourceAsset"));
  var row=Activator.CreateInstance(T("StatDisplayRow"));((IList)Field(row,"cells")).Add(cell);((IList)Field(Field(Read(meta,"StatDisplay"),"baseStats"),"rows")).Add(row);
 }
 [UnityTest] public IEnumerator CraftUncreatedHullOpensWithoutChangingDraftOrScroll()
 {
  Item(true);Set(content,"id","uncreated-hull");var progress=Progress(out var save);
  var info=CraftInfo(true,progress,out var flow,out var presenter,out var click);InspectCraft(info);
  Assert.That(Call(progress,"IsOwned",content),Is.False);Assert.That(Read(info,"DisplayedHull"),Is.SameAs(content));
  var before=JsonUtility.ToJson(Call(save,"ReadProgression"));
  var list=new GameObject("Craft catalog",typeof(RectTransform),typeof(ScrollRect));list.transform.SetParent(canvasObject.transform,false);
  var catalog=new GameObject("Entries",typeof(RectTransform));catalog.transform.SetParent(list.transform,false);
  var rect=(RectTransform)catalog.transform;rect.anchoredPosition=new Vector2(0,137);
  var data=new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Left,dragging=true};
  ExecuteEvents.Execute(click.gameObject,data,ExecuteEvents.pointerClickHandler);Assert.That(window.gameObject.activeSelf,Is.False);
  data.dragging=false;ExecuteEvents.Execute(click.gameObject,data,ExecuteEvents.pointerClickHandler);yield return null;
  Assert.That(Read(Read(window,"View"),"Content"),Is.SameAs(content));Assert.That(Read(Read(window,"View"),"Level"),Is.EqualTo(0));
  ExecuteEvents.Execute(window.gameObject,new BaseEventData(EventSystem.current),ExecuteEvents.cancelHandler);
  Assert.That(window.gameObject.activeSelf,Is.False);Assert.That(presenter.gameObject.activeInHierarchy,Is.True);
  Assert.That(Read(flow,"SelectedHull"),Is.Null);Assert.That(((ICollection)Read(flow,"SelectedWeapons")).Count,Is.Zero);Assert.That(rect.anchoredPosition.y,Is.EqualTo(137));
  Assert.That(JsonUtility.ToJson(Call(save,"ReadProgression")),Is.EqualTo(before));
 }
 [UnityTest] public IEnumerator CraftWeaponMatchesHangarAndRefreshesActualProgress()
 {
  Item();ConfigureCraftDamage();Set(content,"id","craft-weapon");var progress=Progress(out var save);
  var entry=Activator.CreateInstance(T("ContentProgressEntry"));Set(entry,"contentId","craft-weapon");Set(entry,"isOwned",true);Set(entry,"upgradeLevel",1);
  ((IDictionary)Field(progress,"entriesById")).Add("craft-weapon",entry);
  var info=CraftInfo(false,progress,out var flow,out var presenter,out var click);InspectCraft(info);
  var before=JsonUtility.ToJson(Call(save,"ReadProgression"));
  var pointer=new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Left};
  ExecuteEvents.Execute(click.gameObject,pointer,ExecuteEvents.pointerClickHandler);yield return null;
  var view=Read(window,"View");Assert.That(Read(view,"Level"),Is.EqualTo(1));
  var stats=(Component)Read(view,"GeneralStats");Assert.That(stats.GetComponentsInChildren<TMP_Text>().Any(t=>t.text=="20"),Is.True);
  string[] craftValues=stats.GetComponentsInChildren<TMP_Text>().Select(t=>t.text).ToArray();Call(window,"Close");
  var hangarObject=new GameObject("Inactive hangar");hangarObject.SetActive(false);hangarObject.transform.SetParent(canvasObject.transform,false);
  var hangar=hangarObject.AddComponent(T("HangarCatalogController"));Set(hangar,"selectedContent",content);Set(hangar,"contentProgressService",progress);Set(hangar,"weaponDetailedDescription",window);
  Call(hangar,"OpenDetailedDescription");yield return null;
  CollectionAssert.AreEqual(craftValues,stats.GetComponentsInChildren<TMP_Text>().Select(t=>t.text).ToArray());Call(window,"Close");
  Call(info,"OpenDetailedDescription");Set(entry,"upgradeLevel",2);((Action)Field(progress,"ProgressChanged"))?.Invoke();yield return null;
  Assert.That(Read(view,"Level"),Is.EqualTo(2));Assert.That(stats.GetComponentsInChildren<TMP_Text>().Any(t=>t.text=="28"),Is.True);
  Assert.That(Read(flow,"FocusedWeapon"),Is.Null);Assert.That(((ICollection)Read(flow,"SelectedWeapons")).Count,Is.Zero);
  var previous=LocalizationSettings.SelectedLocale;
  try{LocalizationSettings.SelectedLocale=LocalizationSettings.AvailableLocales.GetLocale("ru");yield return WaitForText("Уровень");}
  finally{LocalizationSettings.SelectedLocale=previous;}
  // Tap follows the same path as both production contexts, without invoking a craft action.
  ExecuteEvents.Execute(window.gameObject,pointer,ExecuteEvents.pointerDownHandler);ExecuteEvents.Execute(window.gameObject,pointer,ExecuteEvents.pointerUpHandler);
  Assert.That(window.gameObject.activeSelf,Is.False);Assert.That(presenter.gameObject.activeInHierarchy,Is.True);
  Assert.That(JsonUtility.ToJson(Call(save,"ReadProgression")),Is.EqualTo(before));
 }
 [UnityTest] public IEnumerator CraftUnownedWeaponUsesStartLevelAndContextDisableClosesModal()
 {
  Item();ConfigureCraftDamage();Set(content,"id","locked-weapon");var progress=Progress(out _);
  Set(Read(content,"UnlockRequirement"),"type",Enum.Parse(T("ContentUnlockRequirementType"),"CustomCondition"));
  Set(Read(content,"UnlockRequirement"),"conditionId","unmet-test-condition");
  var entry=Activator.CreateInstance(T("ContentProgressEntry"));Set(entry,"contentId","locked-weapon");Set(entry,"isOwned",false);Set(entry,"upgradeLevel",2);
  ((IDictionary)Field(progress,"entriesById")).Add("locked-weapon",entry);
  Assert.That(Read(Call(progress,"GetState",content),"Status").ToString(),Is.EqualTo("Locked"));
  var info=CraftInfo(false,progress,out _,out var presenter,out _);InspectCraft(info);Call(info,"OpenDetailedDescription");yield return null;
  var view=Read(window,"View");Assert.That(Read(view,"Level"),Is.EqualTo(0));
  Assert.That(((Component)Read(view,"GeneralStats")).GetComponentsInChildren<TMP_Text>().Any(t=>t.text=="12"),Is.True);
  presenter.gameObject.SetActive(false);Assert.That(window.gameObject.activeSelf,Is.False);
 }
}
#endif

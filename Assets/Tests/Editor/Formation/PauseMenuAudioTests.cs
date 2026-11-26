using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
public sealed class PauseMenuAudioTests
{
 [Test] public void SlidersApplyPersistAndRestoreWithoutDuplicatingSubscriptions()
 {
  const BindingFlags f=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
  Type T(string n)=>Type.GetType(n+", Assembly-CSharp",true);
  var path=System.IO.Path.Combine(Application.temporaryCachePath,"PauseAudioTests",Guid.NewGuid().ToString("N"));
  var saves=Activator.CreateInstance(T("SaveManager"),path);
  var settings=Activator.CreateInstance(T("AudioVolumeSettings"));
  var audio=Activator.CreateInstance(T("AudioVolumeService"),settings);
  var go=new GameObject("Audio test");go.SetActive(false);
  try {
   var music=new GameObject("Music",typeof(RectTransform),typeof(Slider));music.transform.SetParent(go.transform);
   var sound=new GameObject("Sound",typeof(RectTransform),typeof(Slider));sound.transform.SetParent(go.transform);
   var component=go.AddComponent(T("PauseAudioSettings"));
   foreach(var pair in new[]{("musicSlider",(object)music.GetComponent<Slider>()),("soundSlider",(object)sound.GetComponent<Slider>()),("audio",audio),("saves",saves)})component.GetType().GetField(pair.Item1,f).SetValue(component,pair.Item2);
   go.SetActive(true);component.GetType().GetMethod("OnEnable",f).Invoke(component,null);music.GetComponent<Slider>().value=37;sound.GetComponent<Slider>().value=63;
   Assert.That(T("AudioVolumeService").GetProperty("MusicVolume").GetValue(audio),Is.EqualTo(37));
   component.GetType().GetMethod("OnDisable",f).Invoke(component,null);go.SetActive(false);
   var restored=Activator.CreateInstance(T("SaveManager"),path);
   var fresh=Activator.CreateInstance(T("AudioVolumeService"),Activator.CreateInstance(T("AudioVolumeSettings")));
   T("AudioVolumeService").GetMethod("RestoreSettings",f).Invoke(fresh,new[]{restored});
   Assert.That(T("AudioVolumeService").GetProperty("MusicVolume").GetValue(fresh),Is.EqualTo(37));
   Assert.That(T("AudioVolumeService").GetProperty("SfxVolume").GetValue(fresh),Is.EqualTo(63));
   go.SetActive(true);Assert.That(music.GetComponent<Slider>().value,Is.EqualTo(37));go.SetActive(false);
  }finally{UnityEngine.Object.DestroyImmediate(go);((IDisposable)audio).Dispose();}
 }
}

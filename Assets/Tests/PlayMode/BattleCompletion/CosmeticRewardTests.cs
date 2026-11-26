using System;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class CosmeticRewardTests
{
    const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    readonly List<UnityEngine.Object> objects = new();
    string root; object saves, service, progress, wallet; ScriptableObject level, catalog;
    static Type T(string n) => Type.GetType(n + ", Assembly-CSharp", true);
    static object New(string n, params object[] a) => Activator.CreateInstance(T(n),a);
    static object Get(object o,string n) => o.GetType().GetProperty(n,F).GetValue(o);
    static object Field(object o,string n) => o.GetType().GetField(n,F).GetValue(o);
    static void Set(object o,string n,object v) => o.GetType().GetField(n,F).SetValue(o,v);
    static object Call(object o,string n,params object[] a)
    {
        foreach (var m in o.GetType().GetMethods(F))
        {
            if (m.Name != n || m.GetParameters().Length != a.Length) continue;
            bool ok = true; var p = m.GetParameters(); for(int i=0;i<a.Length;i++) if(a[i]!=null && !p[i].ParameterType.IsInstanceOfType(a[i])) ok=false;
            if(ok) return m.Invoke(o,a);
        }
        throw new MissingMethodException(n);
    }
    ScriptableObject Asset(string n) { var a=ScriptableObject.CreateInstance(T(n));objects.Add(a);return a; }
    object Entry(bool random=false,int type=0,int rarities=15,int count=1,bool repeat=false)
    {
        var e=New("CosmeticRewardEntry");Set(e,"mode",Enum.ToObject(T("CosmeticRewardMode"),random?1:0));
        Set(e,"policy",Enum.ToObject(T("CosmeticRewardPolicy"),repeat?1:0));Set(e,"type",Enum.ToObject(T("CosmeticType"),type));
        Set(e,"allowedRarities",Enum.ToObject(T("CosmeticRarities"),rarities));Set(e,"count",count);Set(e,"contentId","cosmetic.Material.item0");return e;
    }
    void Entries(params object[] entries) { var l=(IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(T("CosmeticRewardEntry")));foreach(var e in entries)l.Add(e);Set(level,"cosmeticRewards",l); }
    object Complete(string id) { var r=New("LevelCompletionResult",level,999,progress,wallet,id);Call(r,"Commit");return r; }
    int Awards(object r) => ((IList)Field(Get(r,"CosmeticRewards"),"awards")).Count;
    bool Equip(int i) => (bool)Call(service,"CanEquip",Enum.ToObject(T("CosmeticType"),2),"item"+i);
    void Reopen() { saves=New("SaveManager",root);service=New("CosmeticService",saves,catalog,new Func<double>(()=>.25));wallet=LevelRewardsTests.CreateWallet(saves,objects);progress=New("LevelProgressService",saves);Set(progress,"cosmetics",service); }
    [SetUp] public void Setup()
    {
        root=Path.Combine(Path.GetTempPath(),"CosmeticTests",Guid.NewGuid().ToString("N"));
        catalog=Asset("CosmeticCatalog");var surfaces=Asset("ShipSurfaceCatalog");var items=Array.CreateInstance(T("ShipSurfaceDefinition"),4);
        for(int i=0;i<4;i++){var d=Asset("ShipSurfaceDefinition");Set(d,"id","item"+i);Set(d,"displayName","Item "+i);Set(d,"rarity",Enum.ToObject(T("ContentRarity"),i));Set(d,"requiresUnlock",true);items.SetValue(d,i);}
        Set(surfaces,"materials",items);Set(catalog,"surfaces",surfaces);level=Asset("LevelConfig");Set(level,"id",999);Set(level,"goldReward",100);Set(level,"coreReward",7);Reopen();
    }
    [TearDown] public void Cleanup()
    {
        foreach(var o in objects)if(o!=null)UnityEngine.Object.DestroyImmediate(o);objects.Clear();
        if(Directory.Exists(root) && Path.GetFullPath(root).StartsWith(Path.Combine(Path.GetTempPath(),"CosmeticTests")+Path.DirectorySeparatorChar))Directory.Delete(root,true);
    }
    [Test] public void FixedUnlockIsWholeAndSurvivesReload() { Assert.That(Equip(0),Is.False);Entries(Entry());Assert.That(Awards(Complete("run")),Is.EqualTo(1));Reopen();Assert.That(Equip(0),Is.True); }
    [Test] public void ReplayedCompletionCannotDuplicateCosmeticsOrCurrency() { Entries(Entry());Complete("run");Reopen();Assert.That(Awards(Complete("run")),Is.EqualTo(1));Assert.That(Get(wallet,"Gold"),Is.EqualTo(100)); }
    [Test] public void OwnedFixedRewardIsSkippedOnRepeat() { Entries(Entry(repeat:true));Complete("a");Assert.That(Awards(Complete("b")),Is.Zero); }
    [Test] public void FirstClearDoesNotRollAgain() { Entries(Entry(true));Complete("a");Assert.That(Awards(Complete("b")),Is.Zero); }
    [Test] public void MultipleEntriesNeverDuplicate() { Entries(Entry(),Entry(),Entry(true,count:4));Assert.That(Awards(Complete("a")),Is.EqualTo(4)); }
    [TestCase(1,15,0)] [TestCase(2,2,1)] [TestCase(2,4,1)] [TestCase(3,15,0)]
    public void RandomFiltersAndEmptyPools(int type,int rarities,int expected) { Entries(Entry(true,type,rarities,4));Assert.That(Awards(Complete("a")),Is.EqualTo(expected)); }
    [Test] public void FullyOwnedPoolTerminates() { Entries(Entry(true,count:4,repeat:true));Assert.That(Awards(Complete("a")),Is.EqualTo(4));Assert.That(Awards(Complete("b")),Is.Zero); }
    [Test] public void FailedWriteRetriesWithoutReroll()
    {
        Call(saves,"InitializeProfile");string path=(string)Get(saves,"ProfilePath");Directory.CreateDirectory(path+".tmp");Entries(Entry(true));
        UnityEngine.TestTools.LogAssert.ignoreFailingMessages=true;
        try { var r=Complete("a");Assert.That(Get(r,"PersistenceStatus").ToString(),Is.EqualTo("PendingRetry"));Assert.That(Awards(r),Is.EqualTo(1));Directory.Delete(path+".tmp");Assert.That(Call(saves,"Flush"),Is.True);Reopen();Assert.That(Awards(Complete("a")),Is.EqualTo(1));Assert.That(Get(wallet,"Gold"),Is.EqualTo(100)); }
        finally { UnityEngine.TestTools.LogAssert.ignoreFailingMessages=false; }
    }
    [Test] public void ReadOnlyDoesNotGrant() { Set(saves,"<IsReadOnly>k__BackingField",true);Entries(Entry());Assert.That(Get(Complete("a"),"RewardsApplied"),Is.False);Assert.That(Equip(0),Is.False); }
}

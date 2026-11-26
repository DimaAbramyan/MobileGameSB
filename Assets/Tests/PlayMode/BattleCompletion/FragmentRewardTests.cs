using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class FragmentRewardTests
{
    const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    readonly List<UnityEngine.Object> owned = new();
    readonly List<ScriptableObject> items = new();
    string root; object saves, wallet, progress, catalog, service, content;
    static Type T(string n) => Type.GetType(n + ", Assembly-CSharp", true);
    static object New(string n, params object[] args) => Activator.CreateInstance(T(n), args);
    static object Get(object o, string n) => o.GetType().GetProperty(n, F).GetValue(o);
    static object Field(object o, string n) => o.GetType().GetField(n, F).GetValue(o);
    static void Set(object o, string n, object value)
    {
        for (var t = o.GetType(); t != null; t = t.BaseType)
        { var f = t.GetField(n, F); if (f != null) { f.SetValue(o, value); return; } }
        throw new MissingFieldException(n);
    }
    static object Call(object o, string name, params object[] args)
    {
        foreach (var m in o.GetType().GetMethods(F))
        {
            var p = m.GetParameters(); if (m.Name != name || p.Length != args.Length) continue;
            bool ok = true; for (int i = 0; i < p.Length; i++) if (args[i] != null && !p[i].ParameterType.IsInstanceOfType(args[i])) ok = false;
            if (ok) return m.Invoke(o, args);
        }
        throw new MissingMethodException(name);
    }
    ScriptableObject Asset(string n) { var a = ScriptableObject.CreateInstance(T(n)); owned.Add(a); return a; }
    object Entry(int mode, int rarity, int amount, int fallback = 0)
    {
        var e = New("FragmentRewardEntry"); Set(e, "selectionMode", Enum.ToObject(T("FragmentSelectionMode"), mode));
        Set(e, "rarity", Enum.ToObject(T("FragmentRarity"), rarity)); Set(e, "amount", amount);
        Set(e, "wishlistFallback", Enum.ToObject(T("FragmentWishlistFallback"), fallback)); return e;
    }
    Array Entries(params object[] entries) { var a = Array.CreateInstance(T("FragmentRewardEntry"), entries.Length); for (int i = 0; i < entries.Length; i++) a.SetValue(entries[i], i); return a; }
    object Grant(string id, params object[] entries) => Call(service, "Grant", id, Entries(entries));
    int Total(object receipt) { int count = 0; foreach (var v in (IList)Field(receipt, "awards")) count += (int)Field(v, "amount"); return count; }
    string Issue(object receipt) => Field(((IList)Field(receipt, "entries"))[0], "issue").ToString();
    int Fragments(int index) => (int)Call(content, "GetFragments", items[index]);
    void Reopen()
    {
        saves = New("SaveManager", root); wallet = LevelRewardsTests.CreateWallet(saves, owned);
        progress = New("LevelProgressService", saves);
        service = New("FragmentRewardService", saves, catalog, new Func<int, int>(n => 0));
        Set(progress, "fragmentRewards", service);
        content = New("ContentProgressService", progress, wallet, saves);
    }
    [SetUp] public void Setup()
    {
        root = Path.Combine(Path.GetTempPath(), "FragmentRewardTests", Guid.NewGuid().ToString("N"));
        var hulls = Asset("HullCatalog"); var weapons = Asset("WeaponCatalog");
        var hl = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(T("HullContentDefinition")));
        var wl = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(T("WeaponContentDefinition")));
        for (int rarity = 0; rarity < 4; rarity++)
            for (int kind = 0; kind < 2; kind++)
            {
                var item = Asset(kind == 0 ? "HullContentDefinition" : "WeaponContentDefinition");
                Set(item, "id", $"fixture-{rarity}-{kind}"); Set(item, "displayName", $"Item {rarity}/{kind}");
                Set(item, "rarity", Enum.ToObject(T("ContentRarity"), rarity)); Set(item, "fragmentUnlockCost", 10);
                items.Add(item); (kind == 0 ? hl : wl).Add(item);
            }
        Set(hulls, "hulls", hl); Set(weapons, "weapons", wl);
        catalog = New("ContentCatalogService", hulls, weapons); Reopen();
    }
    [TearDown] public void Cleanup()
    {
        for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) UnityEngine.Object.DestroyImmediate(owned[i]);
        owned.Clear(); items.Clear();
        if (Directory.Exists(root) && Path.GetFullPath(root).StartsWith(Path.Combine(Path.GetTempPath(), "FragmentRewardTests") + Path.DirectorySeparatorChar)) Directory.Delete(root, true);
    }
    [TestCase(0,-1)] [TestCase(0,0)] [TestCase(0,1)] [TestCase(0,2)] [TestCase(0,3)]
    [TestCase(1,-1)] [TestCase(1,0)] [TestCase(1,1)] [TestCase(1,2)] [TestCase(1,3)]
    public void EveryModeAndRarityUsesOnlyEligibleTargets(int mode, int rarity)
    {
        foreach (var item in items) Call(content, "ToggleWishlist", item);
        var result = Grant("combination", Entry(mode, rarity, 3)); Assert.That(Total(result), Is.EqualTo(3));
        foreach (var a in (IList)Field(result, "awards")) if (rarity >= 0) Assert.That(Convert.ToInt32(Field(a, "rarity")), Is.EqualTo(rarity));
        Assert.That(Issue(result), Is.EqualTo("None"));
    }
    [TestCase(0)] [TestCase(1)] [TestCase(3)] [TestCase(25)] public void AmountAndCapacityAreRespected(int amount)
    {
        var result = Grant("amount", Entry(0, 1, amount));
        Assert.That(Total(result), Is.EqualTo(Math.Min(amount,20)));
        Assert.That(Fragments(2), Is.LessThanOrEqualTo(10)); Assert.That(Fragments(3), Is.LessThanOrEqualTo(10));
        Assert.That(Issue(result), Is.EqualTo(amount > 20 ? "NoEligibleItems" : "None"));
    }
    [Test] public void RepeatedEntriesAndRepeatedDrawsSumWithoutChangingWaveRandom()
    {
        var before = UnityEngine.Random.state; float expected = UnityEngine.Random.value; UnityEngine.Random.state = before;
        var result = Grant("sum", Entry(0,0,2), Entry(0,0,3));
        Assert.That(UnityEngine.Random.value, Is.EqualTo(expected)); UnityEngine.Random.state = before;
        Assert.That(Total(result), Is.EqualTo(5)); Assert.That(((IList)Field(result,"awards")).Count, Is.EqualTo(1));
        Assert.That(Fragments(0), Is.EqualTo(5));
    }
    [Test] public void WishlistFiltersSeveralTrackedItemsAndFallbackNeverChangesRarity()
    {
        Call(content,"ToggleWishlist",items[2]); Call(content,"ToggleWishlist",items[7]);
        var result=Grant("wish",Entry(1,3,2)); Assert.That(Fragments(7),Is.EqualTo(2));
        Assert.That(Field(((IList)Field(result,"entries"))[0],"usedFallback"),Is.False);
        result=Grant("skip",Entry(1,2,2,1));Assert.That(Issue(result),Is.EqualTo("NoMatchingWishlist"));Assert.That(Total(result),Is.Zero);
        result=Grant("fallback",Entry(1,2,2));Assert.That(Total(result),Is.EqualTo(2));
        foreach(var a in (IList)Field(result,"awards"))Assert.That(Convert.ToInt32(Field(a,"rarity")),Is.EqualTo(2));
        Assert.That(Field(((IList)Field(result,"entries"))[0],"usedFallback"),Is.True);
        Reopen();Assert.That(Call(content,"IsWishlisted",items[2]),Is.True);Assert.That(Call(content,"IsWishlisted",items[7]),Is.True);
    }
    [TestCase(-1,0,0)] [TestCase(1,99,0)] [TestCase(1,0,99)] public void InvalidConfigurationHasExplicitResult(int amount,int rarity,int mode)
    {
        var result=Grant("invalid",Entry(mode,rarity,amount));Assert.That(Issue(result),Is.EqualTo("InvalidConfiguration"));Assert.That(Total(result),Is.Zero);
    }
    [Test] public void MissingRarityAndOwnedOrFullItemsAreNotReplacedWithOtherRewards()
    {
        Set(items[6],"isStarterUnlocked",true);Set(items[7],"isStarterUnlocked",true);
        var result=Grant("none",Entry(0,3,2));Assert.That(Issue(result),Is.EqualTo("NoEligibleItems"));Assert.That(Total(result),Is.Zero);
        Assert.That(Get(wallet,"Metal"),Is.EqualTo(0));
    }
    [Test] public void UnlockUsesFragmentsOnceAndUpgradeStillUsesMetal()
    {
        Grant("unlock",Entry(0,0,10));Set(items[0],"maxUpgradeLevel",1);
        var costs=Array.CreateInstance(T("ContentPrice"),1);costs.SetValue(New("ContentPrice",5,0),0);Set(items[0],"upgradePrices",costs);
        Call(wallet,"Add",100,0);Call(saves,"Flush");
        Assert.That(Call(content,"TryPurchase",items[0]),Is.True);Assert.That(Fragments(0),Is.Zero);Assert.That(Get(wallet,"Metal"),Is.EqualTo(100));
        Assert.That(Call(content,"TryPurchase",items[0]),Is.False);Assert.That(Call(content,"TryUpgrade",items[0]),Is.True);Assert.That(Get(wallet,"Metal"),Is.EqualTo(95));
        Reopen();Assert.That(Call(content,"IsOwned",items[0]),Is.True);Assert.That(Call(content,"GetUpgradeLevel",items[0]),Is.EqualTo(1));
        var result=Grant("after-owned",Entry(0,0,1));Assert.That(Field(((IList)Field(result,"awards"))[0],"contentId"),Is.EqualTo("fixture-0-1"));
    }
    [Test] public void PendingRetryReusesReceiptAndUnlockDoesNotConsumeTwice()
    {
        Call(saves,"InitializeProfile");string path=(string)Get(saves,"ProfilePath");Directory.CreateDirectory(path+".tmp");
        var a=Grant("retry",Entry(0,0,10));Assert.That(Get(service,"PersistenceStatus").ToString(),Is.EqualTo("PendingRetry"));
        var b=Grant("retry",Entry(0,0,1));Assert.That(Total(a),Is.EqualTo(Total(b)));Assert.That(Fragments(0),Is.EqualTo(10));
        Assert.That(Call(content,"TryPurchase",items[0]),Is.True);Assert.That(Call(content,"TryPurchase",items[0]),Is.False);
        Directory.Delete(path+".tmp");Assert.That(Call(saves,"Flush"),Is.True);Reopen();
        Assert.That(Call(content,"IsOwned",items[0]),Is.True);Assert.That(Fragments(0),Is.Zero);
        Assert.That(Total(Grant("retry",Entry(0,0,50))),Is.EqualTo(10));Assert.That(Fragments(0),Is.Zero);
    }
    [Test] public void ReadOnlyCannotGrantTrackOrUnlock()
    {
        Grant("before",Entry(0,0,10));saves.GetType().GetProperty("IsReadOnly").GetSetMethod(true).Invoke(saves,new object[]{true});
        Assert.That(Issue(Grant("readonly",Entry(0,0,10))),Is.EqualTo("ReadOnly"));
        Assert.That(Call(content,"TryPurchase",items[0]),Is.False);Assert.That(Call(content,"ToggleWishlist",items[0]),Is.False);Assert.That(Fragments(0),Is.EqualTo(10));
    }
    [Test] public void FirstCompletionMultipleEntriesAndRetryAreAtomicWithCheckpointRemoval()
    {
        var level=Asset("LevelConfig");Set(level,"id",7);Set(level,"goldReward",30);Set(level,"coreReward",2);
        var list=(IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(T("FragmentRewardEntry")));list.Add(Entry(0,1,2));list.Add(Entry(0,1,3));Set(level,"fragmentRewards",list);
        // Existing checkpoint payload is not interpreted or re-awarded by the completion transaction.
        var method=GetType().GetMethod(nameof(ActivateRun),F).MakeGenericMethod(T("RunStateSaveData"));
        Call(saves,"UpdateRunState",Delegate.CreateDelegate(typeof(Action<>).MakeGenericType(T("RunStateSaveData")),method),true);
        string path=(string)Get(saves,"ProfilePath");Directory.CreateDirectory(path+".tmp");
        var result=New("LevelCompletionResult",level,7,progress,wallet);Call(result,"Commit");Call(result,"Commit");
        Assert.That(Total(Get(result,"FragmentRewards")),Is.EqualTo(5));Assert.That(Field(Call(saves,"ReadRunState"),"hasActiveRun"),Is.False);
        Assert.That(Get(wallet,"Gold"),Is.EqualTo(30));Assert.That(Get(wallet,"Chip"),Is.EqualTo(2));
        Assert.That(Get(result,"PersistenceStatus").ToString(),Is.EqualTo("PendingRetry"));
        Directory.Delete(path+".tmp");Call(saves,"Flush");Reopen();
        var next=New("LevelCompletionResult",level,7,progress,wallet);Call(next,"Commit");
        Assert.That(Get(next,"FragmentRewards"),Is.Null);Assert.That(Fragments(2),Is.EqualTo(5));Assert.That(Get(wallet,"Chip"),Is.EqualTo(2));
        Assert.That(Get(wallet,"Gold"),Is.EqualTo(60));
    }
    ScriptableObject RewardLevel(int id, int difficulty, params object[] rewards)
    {
        var level = Asset("LevelConfig"); Set(level, "id", id); Set(level, "difficulty", Enum.ToObject(T("LevelDifficulty"), difficulty));
        Set(level, "goldReward", 30); Set(level, "coreReward", 2);
        var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(T("FragmentRewardEntry")));
        foreach (var reward in rewards) list.Add(reward);
        Set(level, "fragmentRewards", list); return level;
    }
    object Win(ScriptableObject level)
    {
        var result = New("LevelCompletionResult", level, (int)Get(level, "Id"), progress, wallet);
        Call(result, "Commit"); return result;
    }
    [TestCase(0,0)] [TestCase(0,1)] [TestCase(0,2)]
    [TestCase(1,0)] [TestCase(1,1)] [TestCase(1,2)]
    [TestCase(2,0)] [TestCase(2,1)] [TestCase(2,2)]
    public void LevelFragmentsAreOneTimeAcrossAllDifficultyOrders(int first, int second)
    {
        var result = Win(RewardLevel(7, first, Entry(0,1,3)));
        Assert.That(Total(Get(result,"FragmentRewards")), Is.EqualTo(3));
        Assert.That(Field(Get(result,"FragmentRewards"),"rewardId"), Is.EqualTo("level-first:7"));
        Reopen();
        result = Win(RewardLevel(7, second, Entry(0,1,3)));
        Assert.That(Get(result,"FragmentRewards"), Is.Null); Assert.That(Fragments(2), Is.EqualTo(3));
        Assert.That(Get(wallet,"Gold"), Is.EqualTo(60));
        Assert.That(Get(wallet,"Chip"), Is.EqualTo(first == second ? 2 : 4), "Difficulty-specific chip rules must not change");
        Assert.That(Call(progress,"IsLevelCompleted",7,Enum.ToObject(T("LevelDifficulty"),second)), Is.True);
    }
    [TestCase(0)] [TestCase(1)] [TestCase(2)]
    public void ExistingCompletionWithoutFragmentReceiptBlocksAllDifficulties(int completedDifficulty)
    {
        Call(progress,"MarkLevelCompleted",7,Enum.ToObject(T("LevelDifficulty"),completedDifficulty)); Reopen();
        for (int difficulty=0;difficulty<3;difficulty++)
            Assert.That(Get(Win(RewardLevel(7,difficulty,Entry(0,1,3))),"FragmentRewards"), Is.Null);
        Assert.That(Fragments(2), Is.Zero);
        Assert.That(Total(Get(Win(RewardLevel(8,0,Entry(0,1,2))),"FragmentRewards")), Is.EqualTo(2), "Other levels remain eligible");
    }
    [TestCase("level-first:7:0")] [TestCase("level-first:7:1")] [TestCase("level-first:7:2")] [TestCase("level-first:7")]
    public void ExistingReceiptsBlockReissueEvenWithoutCompletionMarkers(string receiptId)
    {
        Grant(receiptId,Entry(0,1,2)); Reopen();
        Assert.That(Get(Win(RewardLevel(7,2,Entry(0,1,3))),"FragmentRewards"), Is.Null);
        Assert.That(Fragments(2), Is.EqualTo(2));
    }
    [Test] public void SimilarLevelIdInLegacyReceiptDoesNotBlockAnotherLevel()
    {
        Grant("level-first:70:0",Entry(0,1,2)); Reopen();
        Assert.That(Total(Get(Win(RewardLevel(7,0,Entry(0,1,3))),"FragmentRewards")), Is.EqualTo(3));
        Assert.That(Fragments(2), Is.EqualTo(5));
    }
    [Test] public void PendingFirstCompletionBlocksOtherDifficultyBeforeAndAfterRetry()
    {
        Call(saves,"InitializeProfile"); string path=(string)Get(saves,"ProfilePath");Directory.CreateDirectory(path+".tmp");
        Assert.That(Total(Get(Win(RewardLevel(7,1,Entry(0,1,3))),"FragmentRewards")),Is.EqualTo(3));
        Assert.That(Get(service,"PersistenceStatus").ToString(),Is.EqualTo("PendingRetry"));
        Assert.That(Get(Win(RewardLevel(7,2,Entry(0,1,3))),"FragmentRewards"),Is.Null);
        Assert.That(Fragments(2),Is.EqualTo(3));Directory.Delete(path+".tmp");Call(saves,"Flush");Reopen();
        Assert.That(Get(Win(RewardLevel(7,0,Entry(0,1,3))),"FragmentRewards"),Is.Null);
        Assert.That(Fragments(2),Is.EqualTo(3));Assert.That(Get(wallet,"Chip"),Is.EqualTo(6));
    }
    [Test] public void FreshProfileMixedLevelRewardsAccumulateUnlockBothKindsAndSurviveRestart()
    {
        Assert.That(Fragments(0),Is.Zero);Assert.That(Fragments(3),Is.Zero);
        Assert.That(Call(content,"IsOwned",items[0]),Is.False);Assert.That(Call(content,"IsOwned",items[3]),Is.False);
        Call(content,"ToggleWishlist",items[3]);
        for(int id=1;id<=3;id++)
        {
            var result=Win(RewardLevel(id,id-1,Entry(0,0,2),Entry(1,1,3),Entry(0,0,1),Entry(0,2,1),Entry(1,3,1)));
            Assert.That(((IList)Field(Get(result,"FragmentRewards"),"entries")).Count,Is.EqualTo(5));
            Assert.That(Total(Get(result,"FragmentRewards")),Is.EqualTo(8));Call(result,"Commit");
        }
        Reopen(); Assert.That(Fragments(0),Is.EqualTo(9));Assert.That(Fragments(3),Is.EqualTo(9));
        Assert.That(Fragments(4),Is.EqualTo(3));Assert.That(Fragments(6),Is.EqualTo(3));
        Assert.That(Call(content,"IsWishlisted",items[3]),Is.True);
        Assert.That(Call(content,"TryPurchase",items[0]),Is.False);Assert.That(Call(content,"TryPurchase",items[3]),Is.False);
        Win(RewardLevel(4,0,Entry(0,0,1),Entry(1,1,1),Entry(0,2,1),Entry(1,3,1)));
        Assert.That(Fragments(0),Is.EqualTo(10));Assert.That(Fragments(3),Is.EqualTo(10));
        Reopen();
        Assert.That(Call(content,"TryPurchase",items[0]),Is.True);Assert.That(Call(content,"TryPurchase",items[3]),Is.True);
        Assert.That(Fragments(0),Is.Zero);Assert.That(Fragments(3),Is.Zero);
        Assert.That(Get(service,"PersistenceStatus").ToString(),Is.EqualTo("Saved"));Reopen();
        Assert.That(Call(content,"IsOwned",items[0]),Is.True);Assert.That(Call(content,"IsOwned",items[3]),Is.True);
        Assert.That(Fragments(0),Is.Zero);Assert.That(Fragments(3),Is.Zero);
        Assert.That(Fragments(4),Is.EqualTo(4));Assert.That(Fragments(6),Is.EqualTo(4));
        Assert.That(Call(content,"TryPurchase",items[0]),Is.False);Assert.That(Call(content,"TryPurchase",items[3]),Is.False);
        Assert.That(Get(Win(RewardLevel(4,1,Entry(0,-1,10))),"FragmentRewards"),Is.Null);
        Assert.That(Fragments(4),Is.EqualTo(4));Assert.That(Fragments(6),Is.EqualTo(4));
    }
    static void ActivateRun<TValue>(TValue run){Set(run,"hasActiveRun",true);Set(run,"modeId","wave-checkpoint");Set(run,"payloadJson","{}");}
    [Test] public void OldProfilesAndStarterItemsRemainUsable()
    {
        Set(items[0],"isStarterUnlocked",true);Assert.That(Call(content,"IsOwned",items[0]),Is.True);
        Assert.That(Fragments(0),Is.Zero);Assert.That(Call(content,"TryPurchase",items[0]),Is.False);
        Reopen();Assert.That(Call(content,"IsOwned",items[0]),Is.True);
    }
#if UNITY_EDITOR
    [Test] public void AnalyticsUsesReceiptOnceThroughPendingRetryAndRepeatedVictory()
    {
        var fake=Activator.CreateInstance(Type.GetType("GameplayAnalyticsFake, Assembly-CSharp-Editor",true));
        var observer=New("Game.Infrastructure.Analytics.GameplayAnalytics",fake,catalog,new Func<double>(()=>0));
        Set(service,"analytics",observer);Set(content,"analytics",observer);
        try
        {
            Call(saves,"InitializeProfile");string path=(string)Get(saves,"ProfilePath");Directory.CreateDirectory(path+".tmp");
            Grant("analytics-receipt",Entry(0,0,3),Entry(0,0,2));
            Grant("analytics-receipt",Entry(0,0,20));
            Assert.That(((IList)Field(fake,"Events")).Count,Is.EqualTo(1));
            Directory.Delete(path+".tmp");Call(saves,"Flush");
            Assert.That(((IList)Field(fake,"Events")).Count,Is.EqualTo(1));
            var victory=Win(RewardLevel(73,0,Entry(0,1,2)));Call(victory,"Commit");
            Assert.That(((IList)Field(fake,"Events")).Count,Is.EqualTo(2));
            Win(RewardLevel(73,1,Entry(0,1,2)));
            Assert.That(((IList)Field(fake,"Events")).Count,Is.EqualTo(2));
        }
        finally {Call(observer,"Dispose");}
    }
#endif

}

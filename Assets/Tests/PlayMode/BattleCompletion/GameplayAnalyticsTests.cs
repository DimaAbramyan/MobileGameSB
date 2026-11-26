#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
public sealed class GameplayAnalyticsTests
{
    const BindingFlags F = BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
    object service, tracker; ScriptableObject level; double now;
    static Type T(string n) => Type.GetType(n+", Assembly-CSharp",true);
    static object New(string n,params object[] a)=>Activator.CreateInstance(T(n),a);
    static object Call(object o,string n,params object[] a)=>o.GetType().GetMethod(n,F).Invoke(o,a);
    static object Field(object o,string n)=>o.GetType().GetField(n,F).GetValue(o);
    static void Set(object o,string n,object v)=>o.GetType().GetField(n,F).SetValue(o,v);
    IList Events=>(IList)Field(service,"Events");
    static object Param(object e,string key)
    {
        var type=e.GetType();while(type.Name!="Event")type=type.BaseType;
        foreach(string n in new[]{"m_Strings","m_Integers","m_Booleans","m_Floats"})
        { var d=(IDictionary)type.GetField(n,F).GetValue(e);if(d.Contains(key))return d[key]; }
        throw new Exception(key);
    }
    int Count(string name){int n=0;foreach(var e in Events){var t=e.GetType();while(t.Name!="Event")t=t.BaseType;if((string)t.GetField("Name",F).GetValue(e)==name)n++;}return n;}
    object Last=>Events[Events.Count-1];
    [SetUp] public void Setup()
    {
        now=0;service=Activator.CreateInstance(Type.GetType("GameplayAnalyticsFake, Assembly-CSharp-Editor",true));
        tracker=New("Game.Infrastructure.Analytics.GameplayAnalytics",service,null,new Func<double>(()=>now));
        level=ScriptableObject.CreateInstance(T("LevelConfig"));Set(level,"id",9);
    }
    void Begin(object checkpoint=null){Call(tracker,"BeginRun","test-run",level,null,checkpoint);Call(tracker,"BeginWave",0,"wave-a");}
    object Outcome(int n)=>Enum.ToObject(T("Game.Infrastructure.Analytics.BattleAnalyticsOutcome"),n);
    [TearDown] public void Cleanup(){Call(tracker,"Dispose");UnityEngine.Object.DestroyImmediate(level);}
    [TestCase(0)] [TestCase(1)] public void TerminalEventsAreLatched(int outcome)
    {Begin();now=4;Call(tracker,"FinishRun",Outcome(outcome));Call(tracker,"FinishRun",Outcome(outcome));Assert.That(Count("level_finished"),Is.EqualTo(1));Assert.That(Count("wave_finished"),Is.EqualTo(outcome==1?1:0));}
    [Test] public void WaveReactivationDoesNotDuplicateFinish()
    {Begin();Call(tracker,"BeginWave",0,"wave-a");Call(tracker,"FinishWave",true);Call(tracker,"FinishWave",true);Call(tracker,"BeginWave",1,"wave-b");Call(tracker,"FinishWave",true);Assert.That(Count("wave_finished"),Is.EqualTo(2));}
    [Test] public void DamageSwitchAndAbilityTotalsAreExactDespiteRateLimit()
    {Begin();Call(tracker,"Damage",2f,3f,Enum.ToObject(T("EnemyDamageType"),0));for(int i=0;i<5;i++){Call(tracker,"ShipSwitched",0,1);Call(tracker,"AbilityUsed",0);}now=2;Call(tracker,"FinishWave",true);Assert.That(Count("ship_switched"),Is.EqualTo(1));Assert.That(Count("ability_used"),Is.EqualTo(1));Assert.That(Param(Last,"shield_damage"),Is.EqualTo(2d));Assert.That(Param(Last,"hp_damage"),Is.EqualTo(3d));Assert.That(Param(Last,"ship_switches"),Is.EqualTo(5L));Assert.That(Param(Last,"ability_uses"),Is.EqualTo(5L));}
    [Test] public void NoConsentNeitherSendsNorAccumulates()
    {Call(service,"RevokeConsent");Begin();Call(tracker,"MetalCollected",30);Assert.That(Call(tracker,"Capture"),Is.Null);Call(service,"GrantConsent");Call(tracker,"FinishRun",Outcome(1));Assert.That(Events.Count,Is.Zero);}
    [Test] public void RevocationDropsExistingRunAndDoesNotReplayAfterGrant()
    {Begin();Call(tracker,"MetalCollected",30);int count=Events.Count;Call(service,"RevokeConsent");Call(service,"GrantConsent");Call(tracker,"FinishRun",Outcome(1));Assert.That(Events.Count,Is.EqualTo(count));}
    [TestCase(false)] [TestCase(true)] public void SenderFailureNeverInterruptsGameplay(bool throwing)
    {Set(service,throwing?"ThrowOnSend":"Reject",true);Assert.DoesNotThrow(()=>{Begin();Call(tracker,"FinishWave",true);Call(tracker,"FinishRun",Outcome(0));});Assert.That(Events.Count,Is.Zero);}
    [Test] public void CheckpointRestoresOnlyBoundaryTotalsAndIncrementsAttempt()
    {Begin();Call(tracker,"MetalCollected",10);Call(tracker,"FinishWave",true);now=3;var snapshot=Call(tracker,"Capture");var c=New("WaveCheckpointData");Set(c,"analytics",snapshot);Set(c,"runId","test-run");Set(c,"waveName","wave-b");Set(c,"levelId",9);Set(c,"waveIndex",1);Call(tracker,"MetalCollected",99);Begin(c);Call(tracker,"CheckpointRestored",c,true);Call(tracker,"FinishRun",Outcome(1));Assert.That(Param(Last,"metal_collected"),Is.EqualTo(10L));Assert.That(Param(Last,"attempt_count"),Is.EqualTo(2L));Assert.That(Count("checkpoint_resumed"),Is.EqualTo(1));}
    [TestCase(0)] [TestCase(1)] [TestCase(2)] public void MetaEventsRespectPersistence(int status)
    {var item=ScriptableObject.CreateInstance(T("HullContentDefinition"));try{var s=Enum.ToObject(T("SavePersistenceStatus"),status);Call(tracker,"ItemUnlocked",item,s);Call(tracker,"ItemUpgraded",item,1,New("ContentPrice",3,0),s);Call(tracker,"WishlistChanged",item,true,s);Assert.That(Events.Count,Is.EqualTo(s.ToString()=="ReadOnly"?0:3));}finally{UnityEngine.Object.DestroyImmediate(item);}}
}
#endif

using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class FragmentRewardValidationTests
{
    static Type T(string n) => Type.GetType(n + ", Assembly-CSharp", true);
    [TestCase(0,-1,0,true)] [TestCase(1,3,5,true)] [TestCase(0,0,-1,false)]
    [TestCase(99,0,1,false)] [TestCase(0,99,1,false)]
    public void RewardConfigurationReportsInvalidValues(int mode,int rarity,int amount,bool valid)
    {
        var e=Activator.CreateInstance(T("FragmentRewardEntry"));
        e.GetType().GetField("selectionMode").SetValue(e,Enum.ToObject(T("FragmentSelectionMode"),mode));
        e.GetType().GetField("rarity").SetValue(e,Enum.ToObject(T("FragmentRarity"),rarity));
        e.GetType().GetField("amount").SetValue(e,amount);
        Assert.That(e.GetType().GetProperty("IsValid").GetValue(e),Is.EqualTo(valid));
    }
    [Test] public void LevelInspectorSerializesArbitraryRewardListsAndDuplicateEntries()
    {
        var level=ScriptableObject.CreateInstance(T("LevelConfig"));
        try{
            var so=new SerializedObject(level);var entries=so.FindProperty("fragmentRewards");Assert.That(entries,Is.Not.Null);
            entries.arraySize=5;
            for(int i=0;i<5;i++){var entry=entries.GetArrayElementAtIndex(i);entry.FindPropertyRelative("amount").intValue=i+1;entry.FindPropertyRelative("rarity").intValue=-1;}
            so.ApplyModifiedPropertiesWithoutUndo();
            string json=JsonUtility.ToJson(level);var restored=ScriptableObject.CreateInstance(T("LevelConfig"));
            try{JsonUtility.FromJsonOverwrite(json,restored);var copy=new SerializedObject(restored).FindProperty("fragmentRewards");Assert.That(copy.arraySize,Is.EqualTo(5));Assert.That(copy.GetArrayElementAtIndex(4).FindPropertyRelative("amount").intValue,Is.EqualTo(5));}
            finally{UnityEngine.Object.DestroyImmediate(restored);}
        }finally{UnityEngine.Object.DestroyImmediate(level);}
    }
    [Test] public void OldContentEntriesKeepOwnershipAndInitializeNewFragmentFields()
    {
        var profile=JsonUtility.FromJson("{\"progression\":{\"content\":{\"entries\":[{\"contentId\":\"legacy-owned\",\"isOwned\":true,\"upgradeLevel\":2}]}}}",T("PlayerSaveData"));
        T("PlayerSaveMigration").GetMethod("Normalize").Invoke(null,new[]{profile});
        var progress=T("PlayerSaveData").GetField("progression").GetValue(profile);var content=progress.GetType().GetField("content").GetValue(progress);
        foreach(string field in new[]{"fragments","wishlistIds","fragmentRewards"})Assert.That(((IList)content.GetType().GetField(field).GetValue(content)).Count,Is.Zero);
        var owned=((IList)content.GetType().GetField("entries").GetValue(content))[0];Assert.That(owned.GetType().GetField("isOwned").GetValue(owned),Is.True);Assert.That(owned.GetType().GetField("upgradeLevel").GetValue(owned),Is.EqualTo(2));
    }
}

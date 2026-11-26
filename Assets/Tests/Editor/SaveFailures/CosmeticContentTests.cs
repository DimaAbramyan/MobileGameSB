using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class CosmeticContentTests
{
    [Test] public void NineNewItemsHaveStableUniqueIdsRaritiesAndPreviews()
    {
        var type=Type.GetType("CosmeticCatalog, Assembly-CSharp",true);
        var catalog=AssetDatabase.LoadAssetAtPath("Assets/GameContent/Cosmetics/Rewards/CosmeticCatalog.asset",type);
        Assert.That(catalog,Is.Not.Null);var args=new object[]{null};Assert.That(type.GetMethod("IsValid").Invoke(catalog,args),Is.True,args[0]?.ToString());
        var seen=new HashSet<string>();int locked=0;var expected=new Dictionary<string,string>{{"ion-sparks","Rare"},{"plasma-wake","Epic"},{"singularity-echo","Legendary"},{"satin-alloy","Common"},{"carbon-composite","Rare"},{"prismatic-alloy","Legendary"},{"hazard","Common"},{"arctic","Rare"},{"nebula","Epic"}};
        foreach(var item in (IEnumerable)type.GetMethod("ReadItems").Invoke(catalog,null))
        {
            object P(string n)=>item.GetType().GetProperty(n).GetValue(item);
            Assert.That(seen.Add((string)P("ContentId")),Is.True);
            if(!(bool)P("RequiresUnlock"))continue;locked++;
            Assert.That(expected[(string)P("LocalId")],Is.EqualTo(P("Rarity").ToString()));Assert.That(P("Icon"),Is.Not.Null);Assert.That(P("Asset"),Is.Not.Null);
        }
        Assert.That(locked,Is.EqualTo(9));
    }
}

using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class PixelTrailCraftLifecycleTests
{
    private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static Type T(string name) => Type.GetType(name + ", Assembly-CSharp", true);
    private static object Call(object target, string method, params object[] args)
        => target.GetType().GetMethod(method, All).Invoke(target, args);
    private static object Get(object target, string field) => target.GetType().GetField(field, All).GetValue(target);
    private static object Ship(string name, string style)
        => JsonUtility.FromJson("{\"shipId\":7,\"shipName\":\"" + name
            + "\",\"hullContentId\":\"7\",\"trail\":{\"styleId\":\"" + style
            + "\",\"baseColor\":{\"r\":0,\"g\":0,\"b\":1,\"a\":1}}}", T("SaveShip"));

    [Test]
    public void SameHullCraftsSaveIndependentlyAndBattlePayloadCopiesTheChoice()
    {
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, "../AgentArtifacts/Stage7Tests", Guid.NewGuid().ToString("N")));
        try
        {
            var manager = Activator.CreateInstance(T("SaveManager"), root);
            var first = Ship("Blue Vortex", "vortex");
            var second = Ship("No Trail", "none");
            Assert.That(Call(manager, "TrySaveNewShip", first, null), Is.EqualTo(true));
            Assert.That(Call(manager, "TrySaveNewShip", second, null), Is.EqualTo(true));
            var reloaded = Activator.CreateInstance(T("SaveManager"), root);
            var ships = (System.Collections.IEnumerable)reloaded.GetType().GetProperty("SavedShips").GetValue(reloaded);
            int count = 0;
            foreach (var ship in ships)
            {
                string expected = (string)Get(ship, "shipName") == "Blue Vortex" ? "vortex" : "none";
                Assert.That(Get(Get(ship, "trail"), "styleId"), Is.EqualTo(expected));
                var battle = T("BattleLaunchService").GetMethod("ToBattleSaveData", All).Invoke(null, new[] { ship });
                Assert.That(Get(Get(battle, "trail"), "styleId"), Is.EqualTo(expected));
                Assert.That(Get(Get(battle, "trail"), "baseColor"), Is.EqualTo(Color.blue));
                Assert.That(Get(battle, "trail"), Is.Not.SameAs(Get(ship, "trail")));
                var restored = Call(battle, "ConvertToSaveShip");
                Assert.That(Get(Get(restored, "trail"), "styleId"), Is.EqualTo(expected));
                count++;
            }
            Assert.That(count, Is.EqualTo(2));
            Assert.That(Call(reloaded, "ReadHullTrail", "7"), Is.Null, "Craft editing must not write a global hull override.");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Test]
    public void UpdateFailureIsReportedAndDoesNotReplaceTheSavedCraft()
    {
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, "../AgentArtifacts/Stage7Tests", Guid.NewGuid().ToString("N")));
        try
        {
            var manager = Activator.CreateInstance(T("SaveManager"), root);
            var ship = Ship("Locked", "dense");
            Assert.That(Call(manager, "TrySaveNewShip", ship, null), Is.EqualTo(true));
            string path = Path.Combine(root, "Saves", "Locked.json");
            T("ShipTrailSettings").GetField("styleId").SetValue(Get(ship, "trail"), "vortex");
            using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                object[] args = { ship, null };
                Assert.That(Call(manager, "TryUpdateShip", args), Is.EqualTo(false));
                Assert.That(args[1], Is.Not.Null.And.Not.Empty);
            }
            var reloaded = Activator.CreateInstance(T("SaveManager"), root);
            var ships = (System.Collections.IEnumerable)reloaded.GetType().GetProperty("SavedShips").GetValue(reloaded);
            foreach (var saved in ships) Assert.That(Get(Get(saved, "trail"), "styleId"), Is.EqualTo("dense"));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Test]
    public void CatalogRejectsDuplicateIdsAndOldBattleDataDefaultsToNone()
    {
        var asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Config/PixelTrails/Craft/TrailCatalog.asset");
        var catalog = UnityEngine.Object.Instantiate(asset);
        try
        {
            object[] args = { null };
            Assert.That(Call(catalog, "IsConfigurationValid", args), Is.EqualTo(true));
            var styles = (Array)Get(catalog, "styles");
            styles.GetValue(1).GetType().GetField("id").SetValue(styles.GetValue(1), "none");
            Assert.That(Call(catalog, "IsConfigurationValid", args), Is.EqualTo(false));
            var old = JsonUtility.FromJson("{\"shipId\":7,\"shipName\":\"Old\"}", T("SaveData"));
            var restored = Call(old, "ConvertToSaveShip");
            Assert.That(Get(Get(restored, "trail"), "styleId"), Is.EqualTo("none"));
        }
        finally { UnityEngine.Object.DestroyImmediate(catalog); }
    }
}

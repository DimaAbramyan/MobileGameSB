using System;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

// The game currently lives in Assembly-CSharp. A test asmdef cannot reference that
// predefined assembly, so this fixture exercises its public API through reflection.
public sealed class SaveFailureTests
{
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    string root;
    readonly List<UnityEngine.Object> objects = new();
    static Type TypeOf(string name) => Type.GetType(name + ", Assembly-CSharp", true);
    static object New(string name, params object[] args) => Activator.CreateInstance(TypeOf(name), args);
    static object Get(object obj, string name) => obj.GetType().GetProperty(name, Flags).GetValue(obj);
    static object Call(object obj, string name, params object[] args)
    {
        foreach (var method in obj.GetType().GetMethods(Flags))
        {
            if (method.Name != name || method.GetParameters().Length != args.Length) continue;
            var parameters = method.GetParameters();
            bool match = true;
            for (int i = 0; i < args.Length; i++)
                if (args[i] != null && !parameters[i].ParameterType.IsInstanceOfType(args[i])) match = false;
            if (match) return method.Invoke(obj, args);
        }
        throw new MissingMethodException(name);
    }
    static void Field(object obj, string name, object value)
    {
        for (var type = obj.GetType(); type != null; type = type.BaseType)
        {
            var field = type.GetField(name, Flags);
            if (field == null) continue;
            field.SetValue(obj, value); return;
        }
        throw new MissingFieldException(name);
    }
    ScriptableObject Asset(string type)
    {
        var asset = ScriptableObject.CreateInstance(TypeOf(type)); objects.Add(asset); return asset;
    }
    object Wallet(object saves)
    {
        var catalog = Asset("ResourceCatalog");
        foreach (string kind in new[] { "Metal", "Gold", "Chip" })
        {
            var definition = Asset("ResourceDefinition");
            Field(definition, "kind", Enum.Parse(TypeOf("ResourceKind"), kind));
            Field(catalog, kind.ToLowerInvariant(), definition);
        }
        return New("PlayerResourceWallet", catalog, saves);
    }
    object Content()
    {
        var content = Asset("HullContentDefinition");
        Field(content, "id", "save-failure-fixture");
        Field(content, "fragmentUnlockCost", 10);
        Field(content, "maxUpgradeLevel", 1);
        var prices = Array.CreateInstance(TypeOf("ContentPrice"), 1);
        prices.SetValue(New("ContentPrice", 5, 0), 0);
        Field(content, "upgradePrices", prices);
        return content;
    }
    static void SeedFragments<T>(T value)
    {
        var data = value.GetType().GetField("content").GetValue(value);
        var balances = (System.Collections.IList)data.GetType().GetField("fragments").GetValue(data);
        var entry = New("ContentFragmentBalance"); Field(entry, "contentId", "save-failure-fixture"); Field(entry, "amount", 10); balances.Add(entry);
    }
    [SetUp] public void SetUp()
    {
        root = Path.Combine(Path.GetTempPath(), "GameSaveFailureTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
    }
    [TearDown] public void TearDown()
    {
        foreach (var obj in objects) UnityEngine.Object.DestroyImmediate(obj);
        objects.Clear();
        if (root != null && Path.GetFullPath(root).StartsWith(Path.Combine(Path.GetTempPath(), "GameSaveFailureTests") + Path.DirectorySeparatorChar))
            Directory.Delete(root, true);
    }
    [Test] public void PurchaseAndUpgradeSurviveWriteFailureAndRetryWithoutDoubleCharge()
    {
        var saves = New("SaveManager", root); Call(saves, "InitializeProfile");
        var wallet = Wallet(saves); Call(wallet, "Add", 100, 0); Assert.That(Call(saves, "Flush"), Is.True);
        var service = New("ContentProgressService", New("LevelProgressService", saves), wallet, saves);
        var content = Content(); string path = (string)Get(saves, "ProfilePath");
        var seed = typeof(SaveFailureTests).GetMethod(nameof(SeedFragments), Flags | BindingFlags.Static).MakeGenericMethod(TypeOf("ProgressionSaveData"));
        Call(saves, "UpdateProgression", Delegate.CreateDelegate(typeof(Action<>).MakeGenericType(TypeOf("ProgressionSaveData")), seed), true);
        Directory.CreateDirectory(path + ".tmp"); // Deterministic I/O failure; never touch player saves.
        Assert.That(Call(service, "TryPurchase", content), Is.True, "Accepted in memory, not durable yet");
        Assert.That(Get(service, "PersistenceStatus").ToString(), Is.EqualTo("PendingRetry"));
        Assert.That(Get(saves, "IsDirty"), Is.True);
        Assert.That(Get(wallet, "Metal"), Is.EqualTo(100));
        Assert.That(Call(service, "IsOwned", content), Is.True);
        Assert.That(Call(service, "TryPurchase", content), Is.False, "Cannot charge twice for the same purchase");
        Assert.That(Call(service, "TryUpgrade", content), Is.True);
        Assert.That(Get(wallet, "Metal"), Is.EqualTo(95));
        Assert.That(Call(service, "GetUpgradeLevel", content), Is.EqualTo(1));
        Assert.That(Call(saves, "Flush"), Is.False, "Repeated failure retains changes");
        Directory.Delete(path + ".tmp");
        Assert.That(Call(saves, "Flush"), Is.True);
        Assert.That(Get(service, "PersistenceStatus").ToString(), Is.EqualTo("Saved"));
        Assert.That(Get(saves, "IsDirty"), Is.False);
        var reloaded = New("SaveManager", root); var restoredWallet = Wallet(reloaded);
        var restored = New("ContentProgressService", New("LevelProgressService", reloaded), restoredWallet, reloaded);
        Assert.That(Get(restoredWallet, "Metal"), Is.EqualTo(95));
        Assert.That(Call(restored, "GetUpgradeLevel", content), Is.EqualTo(1));
        Assert.That(File.Exists(path + ".bak"), Is.True);
    }
    [Test] public void ReadOnlyRejectsSpendingPurchaseUpgradeAndRewards()
    {
        string path = Path.Combine(root, "Saves", "Profile", "player.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        const string future = "{\"formatVersion\":999,\"progression\":{}}";
        File.WriteAllText(path, future);
        var saves = New("SaveManager", root); var wallet = Wallet(saves);
        var service = New("ContentProgressService", New("LevelProgressService", saves), wallet, saves);
        var content = Content();
        Assert.That(Get(service, "PersistenceStatus").ToString(), Is.EqualTo("ReadOnly"));
        Call(wallet, "Add", 100, 0);
        Assert.That(Get(wallet, "Metal"), Is.EqualTo(0));
        Assert.That(Call(wallet, "TrySpend", 0, 0), Is.False);
        Assert.That(Call(service, "TryPurchase", content), Is.False);
        Assert.That(Call(service, "TryUpgrade", content), Is.False);
        Assert.That(Call(saves, "Flush"), Is.False);
        Assert.That(File.ReadAllText(path), Is.EqualTo(future));
    }
    [Test] public void WalletSpendingIsPendingUntilRetryAndBackupStillRecovers()
    {
        var saves = New("SaveManager", root); var wallet = Wallet(saves);
        Call(wallet, "Add", 100, 0); Assert.That(Call(saves, "Flush"), Is.True);
        string path = (string)Get(saves, "ProfilePath");
        Directory.CreateDirectory(path + ".tmp");
        Assert.That(Call(wallet, "TrySpend", Enum.Parse(TypeOf("ResourceKind"), "Metal"), 25), Is.True);
        Assert.That(Get(wallet, "PersistenceStatus").ToString(), Is.EqualTo("PendingRetry"));
        Assert.That(Get(wallet, "Metal"), Is.EqualTo(75));
        Directory.Delete(path + ".tmp");
        Assert.That(Call(saves, "Flush"), Is.True);
        Assert.That(Get(Wallet(New("SaveManager", root)), "Metal"), Is.EqualTo(75));
        File.WriteAllText(path, "broken-json");
        var recovered = New("SaveManager", root);
        Assert.That(Get(Wallet(recovered), "Metal"), Is.EqualTo(100), "Validated previous backup survives the failed write and retry");
        Assert.That(Get(recovered, "LastLoadStatus").ToString(), Is.EqualTo("Recovered"));
        Assert.That(Get(recovered, "PersistenceStatus").ToString(), Is.EqualTo("Saved"));
    }
}

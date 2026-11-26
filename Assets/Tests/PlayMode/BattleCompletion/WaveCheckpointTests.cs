using System;
using System.Collections.Generic;
using System.Collections;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class WaveCheckpointTests
{
    const BindingFlags F = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    readonly List<UnityEngine.Object> owned = new();
    object saves, wallet, service, catalog, team, content, level, oldSelected, oldDifficulty;
    int oldIndex; string oldName, root;
    float oldScale;
    static Type T(string name) => Type.GetType(name + ", Assembly-CSharp", true);
    static object New(string type, params object[] args) => Activator.CreateInstance(T(type), args);
    static object Get(object obj, string name) => obj.GetType().GetProperty(name, F).GetValue(obj);
    static object Field(object obj, string name) => obj.GetType().GetField(name, F).GetValue(obj);
    static void Set(object obj, string name, object value)
    {
        for (var type = obj.GetType(); type != null; type = type.BaseType)
        {
            var field = type.GetField(name, F); if (field == null) continue;
            field.SetValue(obj, value); return;
        }
        throw new MissingFieldException(name);
    }
    static object Call(object obj, string name, params object[] args)
    {
        foreach (var method in obj.GetType().GetMethods(F))
        {
            var p = method.GetParameters(); if (method.Name != name || p.Length != args.Length) continue;
            bool ok = true; for (int i = 0; i < p.Length; i++) if (args[i] != null && !p[i].ParameterType.IsInstanceOfType(args[i])) ok = false;
            if (ok) return method.Invoke(obj, args);
        }
        throw new MissingMethodException(name);
    }
    ScriptableObject Asset(string name) { var value = ScriptableObject.CreateInstance(T(name)); owned.Add(value); return value; }
    GameObject Object(string name) { var go = new GameObject(name); owned.Add(go); return go; }
    object Checkpoint(int wave = 0)
    {
        string json = "{\"version\":1,\"runId\":\"fixture-run\",\"levelId\":7,\"difficulty\":0,\"seed\":12345,\"waveIndex\":" + wave
            + ",\"waveName\":\"Wave " + (wave + 1) + "\",\"loadouts\":[{\"shipId\":1,\"hullContentId\":\"checkpoint-hull\",\"WeaponData\":[]}],"
            + "\"loot\":{},\"player\":{\"activeSlot\":0,\"teamLevel\":3,\"effects\":[],\"ships\":[{\"slot\":0,\"health\":6,\"shield\":2,\"maxHealth\":10,\"maxShield\":5,\"passives\":[],\"weapons\":[]}]}}";
        return JsonUtility.FromJson(json, T("WaveCheckpointData"));
    }
    object CreateService(object save, object resourceWallet) => New("WaveCheckpointService", save, resourceWallet, catalog, team, content);
    void AddMetal(int amount) => Call(wallet, "Add", Enum.Parse(T("ResourceKind"), "Metal"), amount);
    [SetUp] public void Setup()
    {
        oldScale = Time.timeScale;
        oldSelected = T("LevelLoader").GetField("SelectedLevelConfig").GetValue(null);
        oldDifficulty = T("LevelLoader").GetProperty("SelectedDifficulty").GetValue(null);
        oldIndex = (int)T("LevelLoader").GetField("LevelIndex").GetValue(null);
        oldName = (string)T("LevelLoader").GetField("LevelName").GetValue(null);
        root = Path.Combine(Path.GetTempPath(), "WaveCheckpointTests", Guid.NewGuid().ToString("N"));
        saves = New("SaveManager", root); wallet = LevelRewardsTests.CreateWallet(saves, owned);
        level = Asset("LevelConfig"); Set(level, "id", 7);
        Set(level, "waves", new[] { Object("Wave 1"), Object("Wave 2"), Object("Wave 3") });
        var definition = Asset("LevelDefinitionConfig"); Set(definition, "normal", level);
        catalog = Asset("LevelCatalog"); var definitions = Array.CreateInstance(T("LevelDefinitionConfig"), 1); definitions.SetValue(definition, 0); Set(catalog, "levelDefinitions", definitions);
        team = New("TeamSave");
        var hullCatalog = Asset("HullCatalog"); var weaponCatalog = Asset("WeaponCatalog");
        var hull = Asset("HullContentDefinition"); Set(hull, "id", "checkpoint-hull");
        var data = Asset("ShipData"); Set(data, "shipId", 1); Set(hull, "data", data); Set(hull, "gameplayPrefab", Object("Configured hull"));
        var hulls = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(T("HullContentDefinition"))); hulls.Add(hull); Set(hullCatalog, "hulls", hulls);
        content = New("ContentCatalogService", hullCatalog, weaponCatalog);
        service = CreateService(saves, wallet);
    }
    [TearDown] public void Cleanup()
    {
        T("LevelLoader").GetField("SelectedLevelConfig").SetValue(null, oldSelected);
        T("LevelLoader").GetField("LevelIndex").SetValue(null, oldIndex); T("LevelLoader").GetField("LevelName").SetValue(null, oldName);
        T("LevelLoader").GetField("<SelectedDifficulty>k__BackingField", F).SetValue(null, oldDifficulty);
        for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) UnityEngine.Object.DestroyImmediate(owned[i]);
        owned.Clear(); Time.timeScale = oldScale;
        if (Directory.Exists(root) && Path.GetFullPath(root).StartsWith(Path.Combine(Path.GetTempPath(), "WaveCheckpointTests") + Path.DirectorySeparatorChar)) Directory.Delete(root, true);
    }
    [TestCase(0)] [TestCase(2)] public void ReloadStartsAtTheStoredWaveBoundary(int wave)
    {
        Assert.That(Call(service, "Capture", Checkpoint(wave)), Is.True);
        var restoredSave = New("SaveManager", root); var restoredWallet = LevelRewardsTests.CreateWallet(restoredSave, owned);
        var restored = CreateService(restoredSave, restoredWallet);
        Assert.That(Field(Call(restored, "Read"), "waveIndex"), Is.EqualTo(wave));
        Assert.That(Call(restored, "TryPrepareContinue"), Is.True);
        Assert.That(Field(Get(restored, "PendingResume"), "waveIndex"), Is.EqualTo(wave));
        Assert.That(Field(Field(Get(restored, "PendingResume"), "player"), "teamLevel"), Is.EqualTo(3));
    }
    [Test] public void LootAfterTheBoundaryIsRolledBackExactlyOnce()
    {
        AddMetal(100); Call(service, "Capture", Checkpoint()); Call(service, "BeginBattle");
        AddMetal(10); Call(saves, "Flush");
        Assert.That(Call(service, "TryPrepareContinue"), Is.True);
        Assert.That(Get(wallet, "Metal"), Is.EqualTo(100));
        Assert.That(Call(service, "TryPrepareContinue"), Is.True);
        Assert.That(Get(wallet, "Metal"), Is.EqualTo(100));
        Assert.That(Get(LevelRewardsTests.CreateWallet(New("SaveManager", root), owned), "Metal"), Is.EqualTo(100));
    }
    [Test] public void FailedContinueWaitsForDurableRollbackAndRetryDoesNotSubtractTwice()
    {
        AddMetal(100); Call(service, "Capture", Checkpoint()); Call(service, "BeginBattle"); AddMetal(8); Call(saves, "Flush");
        string path = (string)Get(saves, "ProfilePath"); Directory.CreateDirectory(path + ".tmp");
        Assert.That(Call(service, "TryPrepareContinue"), Is.False);
        Assert.That(Get(service, "PendingResume"), Is.Null); Assert.That(Get(wallet, "Metal"), Is.EqualTo(100));
        Assert.That(Call(service, "FinishDefeat"), Is.False, "Cannot switch settlement decisions while rollback is pending");
        Directory.Delete(path + ".tmp"); Assert.That(Call(service, "TryPrepareContinue"), Is.True);
        Assert.That(Get(wallet, "Metal"), Is.EqualTo(100));
    }
    [Test] public void CompletingWaveCommitsLootAndDetachesTheSnapshot()
    {
        Call(service, "Capture", Checkpoint()); Call(service, "BeginBattle"); AddMetal(10);
        var boundary = Checkpoint(1); Call(service, "Capture", boundary); Set(boundary, "waveIndex", 2);
        AddMetal(5); Call(saves, "Flush");
        var saved = Call(service, "Read"); Assert.That(Field(saved, "waveIndex"), Is.EqualTo(1));
        Assert.That(Field(Field(saved, "loot"), "metal"), Is.EqualTo(10));
        Call(service, "TryPrepareContinue"); Assert.That(Get(wallet, "Metal"), Is.EqualTo(10));
    }
    [Test] public void AbandonAndNormalDefeatRetainLootWithoutVictoryRewards()
    {
        Call(service, "Capture", Checkpoint()); Call(service, "BeginBattle"); AddMetal(12);
        Assert.That(Call(service, "FinishDefeat"), Is.True); Assert.That(Call(service, "FinishDefeat"), Is.True);
        Assert.That(Get(wallet, "Metal"), Is.EqualTo(12)); Assert.That(Get(wallet, "Gold"), Is.EqualTo(0));
        Assert.That(Get(service, "HasUnfinishedRun"), Is.False);
        var restoredSave = New("SaveManager", root); var restoredWallet = LevelRewardsTests.CreateWallet(restoredSave, owned);
        var restored = CreateService(restoredSave, restoredWallet); Call(restored, "FinishDefeat");
        Assert.That(Get(restoredWallet, "Metal"), Is.EqualTo(12)); Assert.That(Get(restored, "HasUnfinishedRun"), Is.False);
    }
    [Test] public void FailedAbandonAndRetryDoNotPayTwiceOrLoseThePendingDecision()
    {
        Call(service, "Capture", Checkpoint()); Call(service, "BeginBattle"); AddMetal(9); Call(saves, "Flush");
        string path = (string)Get(saves, "ProfilePath"); Directory.CreateDirectory(path + ".tmp");
        Assert.That(Call(service, "FinishDefeat"), Is.False);
        Assert.That(Get(service, "PersistenceStatus").ToString(), Is.EqualTo("PendingRetry"));
        Assert.That(Get(service, "IsAbandonPending"), Is.True); Assert.That(Get(wallet, "Metal"), Is.EqualTo(9));
        Assert.That(Call(service, "FinishDefeat"), Is.False);
        Directory.Delete(path + ".tmp"); Assert.That(Call(service, "FinishDefeat"), Is.True);
        var restoredSave = New("SaveManager", root); var restoredWallet = LevelRewardsTests.CreateWallet(restoredSave, owned);
        Assert.That(Get(CreateService(restoredSave, restoredWallet), "HasUnfinishedRun"), Is.False);
        Assert.That(Get(restoredWallet, "Metal"), Is.EqualTo(9));
    }
    [Test] public void ReadOnlyCannotClaimOrRemoveCheckpoint()
    {
        Call(service, "Capture", Checkpoint());
        // Simulates a profile becoming read-only after loading, preserving its checkpoint.
        saves.GetType().GetProperty("IsReadOnly").GetSetMethod(true).Invoke(saves, new object[] { true });
        Assert.That(Call(service, "FinishDefeat"), Is.False); Assert.That(Call(service, "TryPrepareContinue"), Is.False);
        Assert.That(Get(service, "HasUnfinishedRun"), Is.True);
    }
    [Test] public void RuntimeRestoreFailureRetainsCheckpointAndOffersSafeAbandon()
    {
        Call(service, "Capture", Checkpoint()); Call(service, "MarkRestoreFailed");
        Assert.That(Get(service, "HasUnfinishedRun"), Is.True);
        Assert.That(Call(service, "Read"), Is.Null); Assert.That(Call(service, "TryPrepareContinue"), Is.False);
        Assert.That(Call(service, "FinishDefeat"), Is.True); Assert.That(Get(service, "HasUnfinishedRun"), Is.False);
    }
#if UNITY_EDITOR
    [UnityTest] public IEnumerator RecoveryPrefabLocalizesAndReadOnlyBlocksBothActions()
    {
        Call(service, "Capture", Checkpoint());
        var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefub/UI Prefab/ShowTables/RunRecoveryWindow.prefab");
        var instance = UnityEngine.Object.Instantiate(prefab); owned.Add(instance);
        var view = instance.GetComponent(T("RunRecoveryWindow")); Call(view, "Construct", service);
        var title = Field(view, "title");
        string Text(object value) => (string)Get(value, "text");
        for (int i = 0; i < 60 && (string.IsNullOrEmpty(Text(title)) || string.IsNullOrEmpty(Text(Field(view, "description")))); i++) yield return null;
        Assert.That(Text(title) == "Unfinished run" || Text(title) == "Незавершённый забег", Is.True, Text(title));
        Assert.That(Text(Field(view, "description")), Does.Contain("7"));
        Assert.That(((GameObject)Field(view, "root")).activeSelf, Is.True);
        saves.GetType().GetProperty("IsReadOnly").GetSetMethod(true).Invoke(saves, new object[] { true }); Call(view, "Refresh");
        Assert.That(Get(Field(view, "continueButton"), "interactable"), Is.False);
        Assert.That(Get(Field(view, "abandonButton"), "interactable"), Is.False);
        Call(view, "Abandon"); Assert.That(Get(service, "HasUnfinishedRun"), Is.True);
        var dismiss = (UnityEngine.UI.Button)Field(view, "dismissButton");
        Assert.That(dismiss.interactable, Is.True); dismiss.onClick.Invoke();
        Call(view, "Refresh");
        Assert.That(((GameObject)Field(view, "root")).activeSelf, Is.False);
        Assert.That(Get(service, "HasUnfinishedRun"), Is.True);
        Assert.That(((UnityEngine.UI.Button)Field(view, "openButton")).gameObject.activeSelf, Is.True);
        Call(view, "SetMapVisible", false);
        Assert.That(((GameObject)Field(view, "root")).activeSelf, Is.False);
        Assert.That(((UnityEngine.UI.Button)Field(view, "openButton")).gameObject.activeSelf, Is.False);
        Call(view, "SetMapVisible", true);
        Assert.That(((GameObject)Field(view, "root")).activeSelf, Is.True);
        Call(view, "Dismiss");
        ((UnityEngine.UI.Button)Field(view, "openButton")).onClick.Invoke();
        Assert.That(((GameObject)Field(view, "root")).activeSelf, Is.True);
    }
    [UnityTest] public IEnumerator CorruptRecoveryWindowCanRetryFailedAbandonAndReturnToMenu()
    {
        Call(service, "Capture", Checkpoint()); AddMetal(12);
        var callback = Delegate.CreateDelegate(typeof(Action<>).MakeGenericType(T("RunStateSaveData")),
            GetType().GetMethod(nameof(CorruptRun), F).MakeGenericMethod(T("RunStateSaveData")));
        Call(saves, "UpdateRunState", callback, true);
        var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefub/UI Prefab/ShowTables/RunRecoveryWindow.prefab");
        var instance = UnityEngine.Object.Instantiate(prefab); owned.Add(instance);
        var view = instance.GetComponent(T("RunRecoveryWindow")); Call(view, "Construct", service);
        yield return null; // Start installs listeners and computes button availability.
        for (int i = 0; i < 60 && !(bool)Get(Field(view, "abandonButton"), "interactable"); i++) yield return null;
        Assert.That(Get(Field(view, "continueButton"), "interactable"), Is.False);
        Assert.That(Get(Field(view, "abandonButton"), "interactable"), Is.True);
        string path = (string)Get(saves, "ProfilePath"); Directory.CreateDirectory(path + ".tmp");
        Call(view, "Abandon");
        Assert.That(Get(service, "IsAbandonPending"), Is.True);
        Assert.That(((GameObject)Field(view, "root")).activeSelf, Is.True);
        Call(view, "Dismiss"); Call(view, "Refresh");
        Assert.That(((GameObject)Field(view, "root")).activeSelf, Is.False);
        Directory.Delete(path + ".tmp"); Call(view, "Abandon");
        Assert.That(Get(service, "HasUnfinishedRun"), Is.False);
        Assert.That(Get(service, "PersistenceStatus").ToString(), Is.EqualTo("Saved"));
        var freshSave = New("SaveManager", root);
        Assert.That(Get(CreateService(freshSave, LevelRewardsTests.CreateWallet(freshSave, owned)), "HasUnfinishedRun"), Is.False);
        Assert.That(Get(wallet, "Metal"), Is.EqualTo(12));
    }
#endif
    [TestCase(false)] [TestCase(true)] public void CorruptAndUnknownCheckpointSchemasAreNotRestored(bool unsupportedVersion)
    {
        Call(service, "Capture", Checkpoint());
        var snapshot = Call(saves, "ReadSnapshot"); var run = Field(snapshot, "runState"); Set(run, "payloadJson", "broken-json");
        var actionType = typeof(Action<>).MakeGenericType(T("RunStateSaveData"));
        // Write through the public profile update API with a strongly typed callback built by reflection.
        var setter = GetType().GetMethod(unsupportedVersion ? nameof(UnsupportedRun) : nameof(CorruptRun), F).MakeGenericMethod(T("RunStateSaveData"));
        var callback = Delegate.CreateDelegate(actionType, setter);
        Call(saves, "UpdateRunState", callback, true);
        Assert.That(Call(service, "Read"), Is.Null); Assert.That(Call(service, "TryPrepareContinue"), Is.False);
        Assert.That(Get(service, "HasUnfinishedRun"), Is.True);
    }
    static void CorruptRun<TValue>(TValue value) { Set(value, "payloadJson", "broken-json"); }
    static void UnsupportedRun<TValue>(TValue value) { Set(value, "stateVersion", 99); }
    private (Component player, Component selection, Component[] ships) CreateRealPlayer()
    {
        var host = Object("Checkpoint player"); host.SetActive(false); host.AddComponent<Rigidbody2D>().gravityScale = 0;
        var selection = host.AddComponent(T("ShipSelect")); var player = host.AddComponent(T("PlayerController"));
        var ships = new Component[2];
        for (int i = 0; i < ships.Length; i++)
        {
            var shipObject = Object("Checkpoint ship " + i); shipObject.transform.SetParent(host.transform);
            var ship = shipObject.AddComponent(T("ParentShip")); ships[i] = ship;
            var data = Asset("ShipData"); Set(data, "mass", 1f); Set(data, "maximumHealthPoints", 100f); Set(data, "maximumShieldPoints", 20f);
            Set(ship, "ShipData", data); ship.GetType().GetProperty("RunSlot").GetSetMethod(true).Invoke(ship, new object[] { i });
            shipObject.AddComponent(T("WeaponController"));
            if (i == 0) Set(ship, "activeAbility", shipObject.AddComponent(T("PhantomPhaseActiveAbility")));
        }
        host.SetActive(true); ((Behaviour)player).enabled = false;
        Call(selection, "InitializeShips");
        return (player, selection, ships);
    }
    [TestCase(false)] [TestCase(true)] public void WaveManagerCompletionPersistsTheBeginningOfTheNextWave(bool victory)
    {
        var (player, selection, ships) = CreateRealPlayer();
        var loadout = ((Array)Field(Checkpoint(), "loadouts")).GetValue(0);
        var loadouts = Array.CreateInstance(T("SaveData"), 2); loadouts.SetValue(loadout, 0); loadouts.SetValue(loadout, 1);
        Set(team, "AllSavesThatLoaded", loadouts);
        T("LevelLoader").GetMethod("SelectLevel").Invoke(null, new[] { level });
        var host = Object("Checkpoint wave manager"); host.SetActive(false);
        var manager = host.AddComponent(T("WaveManager")); ((Behaviour)manager).enabled = false;
        Set(manager, "levelCatalog", catalog); Set(manager, "playerController", player); Set(manager, "checkpoints", service);
        Set(manager, "resourceWallet", wallet); Set(manager, "levelProgressService", New("LevelProgressService", saves));
        Set(manager, "enableDebugLogs", false); host.SetActive(true);
        Set(manager, "waveProgressPopup", Object("Waiting popup").AddComponent(T("WaveProgressPopup")));
        Time.timeScale = 0; // Keep transitions pending so fixture wave prefabs never activate.
        Call(service, "BeginBattle"); Call(manager, "CaptureCheckpoint");
        Assert.That(Field(Call(service, "Read"), "waveIndex"), Is.EqualTo(0));
        Call(manager, "CompleteCurrentWave");
        Assert.That(Field(Call(service, "Read"), "waveIndex"), Is.EqualTo(1));
        Call(manager, "CompleteCurrentWave");
        Assert.That(Field(Call(service, "Read"), "waveIndex"), Is.EqualTo(2));
        var restoredSave = New("SaveManager", root);
        var restored = CreateService(restoredSave, LevelRewardsTests.CreateWallet(restoredSave, owned));
        Assert.That(Field(Call(restored, "Read"), "waveIndex"), Is.EqualTo(2));
        Set(manager, "EndGame", Object("Victory"));
        Call(manager, victory ? "ReturnToMap" : "MainHeroIsDead");
        Assert.That(Get(service, "HasUnfinishedRun"), Is.False);
    }
    [TestCase(false)] [TestCase(true)] public void RealShipHealthShieldAndTimedBuffRestoreWithoutMultiplyingAgain(bool charges)
    {
        var (player, selection, ships) = CreateRealPlayer();
        Call(ships[0], "SetHealthPoints", 6f); Call(ships[0], "SetShieldPoints", 2f);
        Call(player, "MultiplyTeamFireRateForSeconds", 2f, 10f);
        var ability = Get(ships[0], "ActiveAbility");
        if (charges)
        {
            Set(ability, "abilityMode", Enum.Parse(T("UltimateAbilityMode"), "Charges"));
            Set(ability, "maxCharges", 3); Set(ability, "currentCharges", 1); Set(ability, "cooldownTimer", 5.5f);
        }
        Call(ability, "Activate", ships[0]);
        var state = Call(player, "CaptureRunState");
        Call(ability, "Release", ships[0]);
        Call(ships[0], "SetHealthPoints", 1f); Call(player, "MultiplyTeamFireRateForSeconds", 5f, 20f);
        Assert.That(Call(player, "RestoreRunState", state), Is.True);
        Assert.That(Get(ships[0], "CurrentHealthPoints"), Is.EqualTo(6f));
        Assert.That(Get(ships[0], "CurrentShieldPoints"), Is.EqualTo(2f));
        var weapons = ships[0].GetComponent(T("WeaponController"));
        Assert.That(Field(weapons, "temporaryFireRateMultiplier"), Is.EqualTo(2f));
        Assert.That(Get(ships[0], "IsIntangible"), Is.True);
        Assert.That(Field(weapons, "shootingSuppressionRequests"), Is.EqualTo(1));
        if (charges)
        { Assert.That(Get(ability, "CurrentCharges"), Is.EqualTo(1)); Assert.That(Get(ability, "CooldownRemaining"), Is.EqualTo(5.5f)); }
        var effects = Get(Get(player, "Effects"), "ActiveEffects");
        Assert.That(((System.Collections.ICollection)effects).Count, Is.EqualTo(1));
    }
    [Test] public void MapNavigationNotifiesRecoveryWhenEnteringAndLeavingMap()
    {
        var host = Object("Map tabs"); host.SetActive(false);
        var tabs = host.AddComponent(T("NewMainMenuTabsController"));
        var bindingType = tabs.GetType().GetNestedType("TabBinding", F);
        var bindings = Array.CreateInstance(bindingType, 2);
        for (int i = 0; i < 2; i++)
        {
            var binding = Activator.CreateInstance(bindingType, true);
            Set(binding, "window", Object("Tab " + i)); bindings.SetValue(binding, i);
        }
        Set(tabs, "tabs", bindings); Set(tabs, "mapTabIndex", 1);
        var observed = new List<bool>();
        Action<bool> handler = visible => observed.Add(visible);
        tabs.GetType().GetEvent("MapVisibilityChanged").AddEventHandler(tabs, handler);
        Call(tabs, "NavigateToTab", 1); Call(tabs, "NavigateToTab", 0);
        CollectionAssert.AreEqual(new[] { true, false }, observed);
        tabs.GetType().GetEvent("MapVisibilityChanged").RemoveEventHandler(tabs, handler);
    }
    [Test] public void DurableBoundarySurvivesLossOfServicesWithoutQuitOrFlush()
    {
        AddMetal(100); Call(service, "Capture", Checkpoint(0)); Call(service, "BeginBattle");
        AddMetal(7); Call(service, "Capture", Checkpoint(1));
        AddMetal(11); Call(service, "Capture", Checkpoint(2)); AddMetal(5);
        // Deliberately never call Flush, EndBattle, OnApplicationQuit or Dispose on old services.
        for (int attempt = 0; attempt < 3; attempt++)
        {
            var freshSave = New("SaveManager", root);
            var freshWallet = LevelRewardsTests.CreateWallet(freshSave, owned);
            var fresh = CreateService(freshSave, freshWallet);
            Assert.That(Call(fresh, "TryPrepareContinue"), Is.True);
            Assert.That(Field(Get(fresh, "PendingResume"), "waveIndex"), Is.EqualTo(2));
            Assert.That(Get(freshWallet, "Metal"), Is.EqualTo(118));
            Assert.That(Field(Field(Get(fresh, "PendingResume"), "loot"), "metal"), Is.EqualTo(18));
        }
    }
    [Test] public void BothShipsSelectionHealthBuffAndCooldownSurviveRepeatedRestore()
    {
        var (player, selection, ships) = CreateRealPlayer();
        Call(ships[0], "SetHealthPoints", 6f); Call(ships[0], "SetShieldPoints", 2f);
        Call(ships[1], "SetHealthPoints", 43f); Call(ships[1], "SetShieldPoints", 9f);
        Call(selection, "RestoreRunSelection", 1);
        Call(player, "MultiplyTeamFireRateForSeconds", 2f, 10f);
        var ability = Get(ships[0], "ActiveAbility"); Set(ability, "cooldownTimer", 5.5f);
        var state = Call(player, "CaptureRunState");
        state = JsonUtility.FromJson(JsonUtility.ToJson(state), T("PlayerRunState"));
        for (int attempt = 0; attempt < 3; attempt++)
        {
            Call(selection, "RestoreRunSelection", 0);
            Call(ships[1], "SetHealthPoints", 1f);
            Assert.That(Call(player, "RestoreRunState", state), Is.True, JsonUtility.ToJson(state));
            Assert.That(Field(Call(player, "CaptureRunState"), "activeSlot"), Is.EqualTo(1));
            Assert.That(Get(ships[0], "CurrentHealthPoints"), Is.EqualTo(6f));
            Assert.That(Get(ships[1], "CurrentHealthPoints"), Is.EqualTo(43f));
            Assert.That(Get(ships[1], "CurrentShieldPoints"), Is.EqualTo(9f));
            Assert.That(Get(ability, "CooldownRemaining"), Is.EqualTo(5.5f));
            foreach (var ship in ships)
                Assert.That(Field(ship.GetComponent(T("WeaponController")), "temporaryFireRateMultiplier"), Is.EqualTo(2f));
            Assert.That(((ICollection)Get(Get(player, "Effects"), "ActiveEffects")).Count, Is.EqualTo(1));
        }
    }
    [Test] public void ContinueAndAbandonLeaveMetaFragmentsAndTheirReceiptUntouched()
    {
        var fragments = New("FragmentRewardService", saves, content);
        var entry = New("FragmentRewardEntry"); Set(entry, "amount", 5);
        var entries = Array.CreateInstance(T("FragmentRewardEntry"), 1); entries.SetValue(entry, 0);
        Call(fragments, "Grant", "prior-level-reward", entries);
        Call(service, "Capture", Checkpoint()); Call(service, "BeginBattle"); AddMetal(8);
        Assert.That(Call(service, "TryPrepareContinue"), Is.True);
        Call(service, "EndBattle"); Assert.That(Call(service, "FinishDefeat"), Is.True);
        Call(fragments, "Grant", "prior-level-reward", entries);
        var saved = Field(Call(saves, "ReadProgression"), "content");
        var balances = (IList)Field(saved, "fragments");
        Assert.That(balances.Count, Is.EqualTo(1)); Assert.That(Field(balances[0], "amount"), Is.EqualTo(5));
        Assert.That(((IList)Field(saved, "fragmentRewards")).Count, Is.EqualTo(1));
    }
    [Test] public void VictoryCommitsRewardsProgressAndCheckpointRemovalTogether()
    {
        Set(level, "goldReward", 30); Set(level, "coreReward", 2); Call(service, "Capture", Checkpoint());
        var progress = New("LevelProgressService", saves); var result = New("LevelCompletionResult", level, 7, progress, wallet);
        Call(result, "Commit"); Call(result, "Commit");
        Assert.That(Get(service, "HasUnfinishedRun"), Is.False); Assert.That(Get(wallet, "Gold"), Is.EqualTo(30));
        var restoredSave = New("SaveManager", root); var restoredWallet = LevelRewardsTests.CreateWallet(restoredSave, owned);
        Assert.That(Get(CreateService(restoredSave, restoredWallet), "HasUnfinishedRun"), Is.False);
        Assert.That(Get(restoredWallet, "Gold"), Is.EqualTo(30)); Assert.That(Get(restoredWallet, "Chip"), Is.EqualTo(2));
    }
#if UNITY_EDITOR
    [Test] public void AnalyticsAbandonWaitsForPersistenceAndDoesNotDuplicate()
    {
        var fake=Activator.CreateInstance(Type.GetType("GameplayAnalyticsFake, Assembly-CSharp-Editor",true));
        var observer=New("Game.Infrastructure.Analytics.GameplayAnalytics",fake,content,new Func<double>(()=>0));
        Set(service,"analytics",observer);
        try
        {
            Assert.That(Call(service,"Capture",Checkpoint(1)),Is.True);
            string path=(string)Get(saves,"ProfilePath");Directory.CreateDirectory(path+".tmp");
            Assert.That(Call(service,"Abandon"),Is.False);
            Assert.That(((IList)Field(fake,"Events")).Count,Is.Zero);
            Directory.Delete(path+".tmp");Call(saves,"Flush");
            Assert.That(((IList)Field(fake,"Events")).Count,Is.EqualTo(2));
            Call(service,"Abandon");Call(saves,"Flush");
            Assert.That(((IList)Field(fake,"Events")).Count,Is.EqualTo(2));
        }
        finally { Call(observer,"Dispose"); }
    }
#endif

    [Test] public void PauseMenuRestartClearsCheckpointAndPendingResumeWithoutAdditionalRewards()
    {
        Call(service,"Capture",Checkpoint(1)); Call(service,"BeginBattle"); AddMetal(9);
        Assert.That(Call(service,"TryPrepareContinue"),Is.True);
        Assert.That(Call(service,"TryPrepareRestart"),Is.True);
        Assert.That(Get(service,"PendingResume"),Is.Null);
        Assert.That(Get(service,"HasUnfinishedRun"),Is.False);
        int metal=(int)Get(wallet,"Metal");
        Assert.That(Call(service,"TryPrepareRestart"),Is.True);
        Assert.That(Get(wallet,"Metal"),Is.EqualTo(metal));
        var restored=New("SaveManager",root); var restoredWallet=LevelRewardsTests.CreateWallet(restored,owned);
        Assert.That(Get(CreateService(restored,restoredWallet),"HasUnfinishedRun"),Is.False);
    }
    [Test] public void PauseMenuRestartReadOnlyPreservesCheckpoint()
    {
        Call(service,"Capture",Checkpoint());
        saves.GetType().GetProperty("IsReadOnly").GetSetMethod(true).Invoke(saves,new object[]{true});
        Assert.That(Call(service,"TryPrepareRestart"),Is.False);
        Assert.That(Get(service,"HasUnfinishedRun"),Is.True);
    }
}

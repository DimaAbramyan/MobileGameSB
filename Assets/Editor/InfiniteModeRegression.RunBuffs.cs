using System;
using System.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static partial class InfiniteModeRegression
{
    // Also called inside every fixture, so direct TestRunner use cannot save/discard user work.
    public static void RunBuffPreflight()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            throw new InvalidOperationException("Run Buff tests require a compiled, imported Editor.");
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty)
                throw new InvalidOperationException("Unsaved scene: " + SceneManager.GetSceneAt(i).path);
        var stage = PrefabStageUtility.GetCurrentPrefabStage();
        if (stage != null) throw new InvalidOperationException("Close the open Prefab Stage before Run Buff tests: " + stage.assetPath);
        foreach (var path in new[] { "Assets/Resources/ProjectContext.prefab", "Assets/Config/Infinite/InfiniteMode.asset" })
        {
            var asset = AssetDatabase.LoadMainAssetAtPath(path);
            if (asset != null && EditorUtility.IsDirty(asset)) throw new InvalidOperationException("Unsaved asset: " + path);
        }
    }

    sealed class BuffFixture : IDisposable
    {
        public readonly Fixture f;
        public readonly RunBuffManager buffs;
        public readonly PlayerController player;
        public readonly ShipSelect select;
        public readonly ParentShip[] ships;
        public readonly RunBuffTestAbility[] abilities;
        public BuffFixture(bool withRegeneration = false, Func<string, GameObject> createGameObject = null, int shipCount = 2)
        {
            if (!Application.isPlaying && createGameObject == null) RunBuffPreflight();
            f = new Fixture(createGameObject); f.Start(); buffs = new RunBuffManager(f.run);
            var host = f.Go("Run Buff isolated team"); host.AddComponent<Rigidbody2D>().gravityScale = 0;
            select = host.AddComponent<ShipSelect>(); player = host.AddComponent<PlayerController>();
            ships = new ParentShip[shipCount];
            abilities = new RunBuffTestAbility[shipCount];
            for (int i = 0; i < shipCount; i++)
            {
                var data = f.Asset<ShipData>(); Set(data, "maximumHealthPoints", 10f); Set(data, "maximumShieldPoints", 2f); Set(data, "mass", 1f);
                var go = f.Go("Run Buff ship " + i); go.transform.SetParent(host.transform);
                var ship = go.AddComponent<ParentShip>(); ships[i] = ship; ship.ShipData = data;
                if (withRegeneration)
                {
                    Set(data, "overrideHealthRegeneration", true); Set(data, "healthRegenCooldown", .3f);
                    Set(data, "overrideShieldRegeneration", true); Set(data, "shieldRegenCooldown", .3f);
                    go.AddComponent<HealthRegeneration>(); go.AddComponent<ShieldRegeneration>();
                }
                typeof(ParentShip).GetProperty("RunSlot").SetValue(ship, i);
                Set(ship, "runBuffs", buffs);
                var ability = go.AddComponent<RunBuffTestAbility>(); abilities[i] = ability;
                Set(ability, "cooldown", 10f); Set(ship, "activeAbility", ability);
                go.AddComponent<WeaponController>().enabled = false;
                go.SetActive(true);
            }
            host.SetActive(true); player.enabled = false;
            if (!Application.isPlaying)
            {
                typeof(PlayerController).GetMethod("Awake", Fields).Invoke(player, null);
                foreach (var ship in ships) ship.Awake();
                foreach (var ability in abilities) typeof(ActiveAbility).GetMethod("Awake", Fields).Invoke(ability, null);
                if (withRegeneration) foreach (var ship in ships)
                {
                    typeof(HealthRegeneration).GetMethod("Awake", Fields).Invoke(ship.GetComponent<HealthRegeneration>(), null);
                    typeof(ShieldRegeneration).GetMethod("Awake", Fields).Invoke(ship.GetComponent<ShieldRegeneration>(), null);
                }
            }
            select.InitializeShips(); buffs.BindTeam(player);
        }
        public void Grant(string id, int count = 1)
        { for (int i = 0; i < count; i++) Check(buffs.TryGrant(id, out string reason), reason); }
        public WaveCheckpointData Snapshot()
        {
            var snapshot = f.Snapshot();
            snapshot.loadouts = new[] { snapshot.loadouts[0], snapshot.loadouts[0] };
            f.team.AllSavesThatLoaded = snapshot.loadouts;
            snapshot.player = player.CaptureRunState(); return snapshot;
        }
        public void Dispose() { buffs.Dispose(); f.Dispose(); }
    }
    static void Near(float actual, float expected, string reason)
        => Check(Mathf.Abs(actual - expected) <= .0001f, reason + $" ({actual} != {expected})");

    public static void RebalancedRunBuffsAndLimits()
    {
        using var b = new BuffFixture();
        var blade = b.ships[1].gameObject.AddComponent<CreateBladeAbility>();
        Set(b.ships[1], "activeAbility", blade);
        Set(b.abilities[0], "cooldownTimer", 5f);
        int previous = 0;
        foreach (int level in new[] { 1, 5, 10, 50, 100 })
        {
            foreach (var buff in b.buffs.GetAvailableBuffs())
                if (buff.Rarity == ContentRarity.Common)
                    b.Grant(buff.Id, level - previous);
            previous = level;
            float Factor(float bonus) => 1f + bonus * level;
            Near(b.buffs.FireRateMultiplier, Factor(.04f), "Fire rate");
            Near(b.abilities[0].CooldownDuration, 10f / Factor(.025f), "Full cooldown");
            Near(b.abilities[0].CooldownRemaining, 5f / Factor(.025f), "In-flight cooldown");
            Near(b.buffs.GetOutgoingDamageMultiplier(EnemyDamageType.Kinetick), Factor(.05f), "Kinetic damage");
            Near(b.buffs.GetOutgoingDamageMultiplier(EnemyDamageType.Plazma), Factor(.05f), "Plasma damage");
            Near(b.buffs.PickupRadiusMultiplier, Factor(.08f), "Pickup radius");
            float damage = MaterializedBladeTrail.GetDamage(10f, b.ships[1], 1f);
            Near(damage, 10f * Factor(.08f), "Ability damage");
            var modifiers = (RunBuffModifiers)typeof(RunBuffManager).GetProperty("Modifiers", Fields).GetValue(b.buffs);
            Near(modifiers.ProjectileSpeed, Factor(.04f), "Projectile speed");
            Near(modifiers.WeaponRange, Factor(.04f), "Weapon range");
            Near(modifiers.ProjectileSize, Factor(.05f), "Projectile size");
            Near(modifiers.DamageRadius, Factor(.05f), "Damage radius");
        }
        b.Grant(OverclockRunBuff.Key);
        foreach (var buff in b.buffs.GetAvailableBuffs())
        {
            if (buff.Rarity == ContentRarity.Common) continue;
            Check(buff.MaximumLevel <= 5 && (buff.Rarity != ContentRarity.Legendary || buff.MaximumLevel == 1), "Invalid rarity cap.");
            b.Grant(buff.Id, buff.MaximumLevel - b.buffs.GetLevel(buff.Id));
            Check(!b.buffs.CanOffer(buff) && !b.buffs.TryGrant(buff.Id, out _), "Cap failed: " + buff.Id);
        }
        var legacy = b.f.run.Current.Copy();
        legacy.runBuffs.version = 1;
        legacy.runBuffs.buffs.Find(progress => progress.id == ExtraChargeRunBuff.Key).level = 5;
        Check(b.f.run.TryRestore(legacy, out _) && b.buffs.GetLevel(ExtraChargeRunBuff.Key) == 5
            && !b.buffs.TryGrant(ExtraChargeRunBuff.Key, out _), "Previously earned charges were lost.");
    }

    public static void EvolutionVictoryCheckpointAndDefeat()
    {
        using var b = new BuffFixture();
        var mode = b.f.config;
        Set(mode.runBuffCatalog, "definitions", new System.Collections.Generic.List<RunBuffDefinition>
            { new EvolutionRunBuff(), new AbilityCooldownRunBuff(), new AbilityDamageRunBuff() });
        b.Grant(EvolutionRunBuff.Key);
        Check(b.f.checkpoint.Capture(b.Snapshot()), "Cannot save first battle.");
        CompleteAdventurerBattle(b.f);
        Check(b.f.checkpoint.Capture(b.Snapshot()) && !b.f.checkpoint.Read().infinite.levelReward.HasEvolutionReward,
            "Evolution triggered in the acquisition battle.");

        Check(b.f.run.TryPrepareNextLevel(out _) && b.f.checkpoint.Capture(b.Snapshot()), "Cannot start next battle.");
        b.abilities[0].TryActivate(b.ships[0]);
        CompleteAdventurerBattle(b.f);
        var boundary = b.Snapshot();
        using (var locked = new System.IO.FileStream(b.f.saves.ProfilePath, System.IO.FileMode.Open,
            System.IO.FileAccess.ReadWrite, System.IO.FileShare.None))
        {
            Check(!b.f.checkpoint.Capture(boundary) && b.f.checkpoint.PersistenceStatus == SavePersistenceStatus.PendingRetry,
                "Victory did not enter save retry.");
            Check(!b.f.checkpoint.Capture(boundary), "Locked save was reported as persisted.");
        }
        Check(b.f.saves.Flush(), "Evolution victory checkpoint failed.");
        var saved = b.f.checkpoint.Read();
        var reward = saved.infinite.levelReward;
        Check(reward.evolutionBuffId == AbilityCooldownRunBuff.Key && reward.evolutionBuffLevel == 1,
            "Evolution selected an incompatible buff or missed its reward.");
        Near(saved.player.ships[0].ability.cooldown, 10f / 1.025f, "Award did not update saved ability recovery.");
        string message = (string)typeof(WaveProgressPopup).GetMethod("FormatInfiniteVictory", Fields)
            .Invoke(null, new object[] { reward, "Ability Cooldown" });
        Check(message.Contains("Ability Cooldown"), "Victory popup omitted the awarded buff.");
        Check(b.f.checkpoint.Capture(boundary) && b.f.checkpoint.TryPrepareContinue()
            && b.buffs.GetLevel(AbilityCooldownRunBuff.Key) == 1, "Repeated settlement granted the buff twice.");
        Check(b.f.run.TryPrepareNextLevel(out _) && b.f.checkpoint.Capture(b.Snapshot()), "Cannot start third battle.");
        CompleteAdventurerBattle(b.f);
        Check(b.f.checkpoint.Capture(b.Snapshot()) && b.f.checkpoint.Read().infinite.levelReward.evolutionBuffLevel == 2,
            "An owned Common buff was excluded.");
        Check(b.f.checkpoint.TryPrepareContinue() && b.f.run.TryPrepareNextLevel(out _)
            && b.f.checkpoint.Capture(b.Snapshot()), "Cannot start the defeat battle.");
        b.f.checkpoint.BeginBattle();
        Check(b.f.checkpoint.FinishDefeat() && !b.f.checkpoint.HasUnfinishedRun && b.buffs.GetLevel(AbilityCooldownRunBuff.Key) == 0,
            "Defeat left a payable Evolution reward.");
    }

    public static void RebalancedRecoveryMigratesLegacyCheckpoint()
    {
        using var b = new BuffFixture();
        b.Grant(AbilityCooldownRunBuff.Key, 2);
        var old = b.Snapshot();
        old.infinite.runBuffs.version = 1;
        old.player.ships[0].ability.cooldown = 5f * .9f * .9f;
        Check(b.f.checkpoint.Capture(old) && b.f.checkpoint.TryPrepareContinue(), "Cannot restore legacy recovery.");
        var migrated = b.f.checkpoint.PendingResume;
        Near(migrated.player.ships[0].ability.cooldown, 5f / 1.05f, "Legacy remaining recovery lost its progress.");
        Check(b.f.checkpoint.Capture(migrated) && b.f.checkpoint.TryPrepareContinue(), "Cannot reopen migrated recovery.");
        Near(b.f.checkpoint.PendingResume.player.ships[0].ability.cooldown, 5f / 1.05f, "Recovery migrated twice.");
    }

    public static void PowerSurgeRareRewardAndLimit()
    {
        using var b = new BuffFixture();
        var map = b.f.Asset<InfiniteMapConfig>();
        map.infiniteMode = b.f.config;
        map.firstAnomalyChance = map.lastAnomalyChance = map.blueprintWeight = 0f;
        map.resourceWeight = 0f;
        foreach (var tier in map.rewardTiers)
        {
            bool rare = tier.rarity == ContentRarity.Rare;
            tier.runBuffWeight = rare ? 1f : 0f;
            if (!rare) continue;
            Check(Array.IndexOf(tier.runBuffIds, PowerSurgeRunBuff.Key) >= 0, "Power Surge is absent from Rare rewards.");
            tier.runBuffIds = new[] { PowerSurgeRunBuff.Key };
        }
        var before = InfiniteMapGenerator.Generate(map, 53);
        foreach (var node in before.nodes)
            if (node.reward != null)
                Check(node.reward.runBuffId == PowerSurgeRunBuff.Key && node.reward.rarity == ContentRarity.Rare, "Wrong reward or rarity.");
        b.Grant(PowerSurgeRunBuff.Key);
        Check(!b.buffs.TryGrant(PowerSurgeRunBuff.Key, out _), "A second Power Surge was granted.");
        map.resourceWeight = 1f;
        var after = InfiniteMapGenerator.Generate(map, 53, null, null, b.f.run.Current.runBuffs);
        foreach (var node in after.nodes)
            if (node.reward != null)
                Check(node.reward.type == InfiniteMapRewardType.Resources, "Owned Power Surge remained eligible.");
    }

    public static IEnumerator PowerSurgePickupsAndCheckpoint()
    {
        using var b = new BuffFixture();
        b.Grant(PowerSurgeRunBuff.Key);
        var fire = PlayerEffectType.TeamFireRate;
        var magnet = PlayerEffectType.TeamMagnetBoost;
        var immunity = PlayerEffectType.TeamInvulnerability;
        var metal = PlayerEffectType.TeamMetalDropBoost;
        var evasion = b.player.Effects.ApplyOrRefresh(PlayerEffectType.EvasiveReflex,
            PlayerEffectPolarity.Positive, PlayerEffectScope.Team, null, 10f);
        var ability = b.player.Effects.ApplyOrRefresh(PlayerEffectType.BlackHoleActive,
            PlayerEffectPolarity.Positive, PlayerEffectScope.SingleShip, b.ships[0], 10f,
            sourceAbility: b.abilities[0]);
        b.ships[0].SetDamageInvulnerableForSeconds(30f);
        var firePickup = Collect<FireRateBuff>();
        Verify(fire, 6f);
        Collect<MagnetBoostBuff>();
        Verify(fire, 9f); Verify(magnet, 12f);
        Collect<TeamInvulnerabilityBuff>();
        Verify(fire, 12f); Verify(magnet, 15f); Verify(immunity, 8f);
        Collect<MetalDropBoostBuff>();
        Verify(fire, 15f); Verify(magnet, 18f); Verify(immunity, 11f); Verify(metal, 16f);
        Check(!firePickup.TryCollect(b.player.CurrentShip), "The same pickup was collected twice.");
        b.select.SwitchShip();
        Check(b.player.CurrentShip == b.ships[1], "Ship switch did not occur.");
        Collect<FireRateBuff>();
        Verify(fire, 15f); Verify(magnet, 21f); Verify(immunity, 14f); Verify(metal, 19f);
        Near(evasion.RemainingDuration, 10f, "A temporary run buff was extended.");
        Near(ability.RemainingDuration, 10f, "An active ability effect was extended.");
        Collect<MetalPickup>(pickup => Set(pickup, "resourceWallet", b.f.wallet));
        Verify(fire, 15f); Verify(magnet, 21f); Verify(immunity, 14f); Verify(metal, 19f);

        var snapshot = b.Snapshot();
        Check(b.f.checkpoint.Capture(snapshot), "Extended timers were rejected by the checkpoint.");
        foreach (var ship in snapshot.player.ships)
        {
            Near(ship.fireTime, 15f, "Weapon and HUD timers differ.");
            Near(ship.magnetTime, 21f, "Magnet and HUD timers differ.");
            Near(ship.pickupInvulnerability, 14f, "Pickup protection and HUD timers differ.");
        }
        Near(snapshot.player.ships[0].invulnerability, 30f, "Independent damage protection was extended.");
        Near(snapshot.player.metalTime, 19f, "Metal multiplier and HUD timers differ.");
        float previousScale = Time.timeScale;
        try
        {
            Time.timeScale = 0f;
            yield return null;
            Verify(magnet, 21f);
            Near(b.player.CaptureRunState().ships[1].magnetTime, 21f, "Gameplay timer advanced during pause.");
        }
        finally { Time.timeScale = previousScale; }

        var saved = JsonUtility.FromJson<WaveCheckpointData>(JsonUtility.ToJson(snapshot));
        Check(b.f.run.TryRestore(saved.infinite, out _) && b.player.RestoreRunState(saved.player), "Checkpoint restore failed.");
        b.buffs.BindTeam(b.player);
        Check(b.buffs.GetLevel(PowerSurgeRunBuff.Key) == 1, "Power Surge was lost on restore.");
        Verify(fire, 15f); Verify(magnet, 21f); Verify(immunity, 14f); Verify(metal, 19f);
        Collect<MagnetBoostBuff>();
        Verify(fire, 18f); Verify(magnet, 21f); Verify(immunity, 17f); Verify(metal, 22f);

        T Collect<T>(Action<T> configure = null) where T : CollectiblePickup
        {
            var pickup = b.f.Go(typeof(T).Name).AddComponent<T>();
            configure?.Invoke(pickup);
            Check(pickup.TryCollect(b.player.CurrentShip), typeof(T).Name + " collection failed.");
            return pickup;
        }

        void Verify(PlayerEffectType type, float duration)
        {
            foreach (var effect in b.player.Effects.ActiveEffects)
                if (effect.Type == type)
                {
                    Near(effect.RemainingDuration, duration, type + " HUD duration differs.");
                    return;
                }
            throw new InvalidOperationException(type + " HUD effect is missing.");
        }
    }

    public static void ContractAndReflexSmoke()
    {
        using var b = new BuffFixture();
        b.Grant("devils-contract");
        b.Grant("second-chance");
        Check(!b.buffs.TryGrant("devils-contract", out _), "Contract must be unique");
        foreach (var ship in b.ships)
        {
            Near(ship.MaximumHealthPoints, 60f, "Contract hull");
            Near(ship.MaximumShieldPoints, 12f, "Contract shield");
            Near(ship.RunFireRateMultiplier, 6f, "Contract fire rate");
        }

        Check(b.buffs.Catalog.TryGet("evasive-reflex", out var reflex), "Missing Evasive Reflex");
        Near(Field<float>(reflex, "dodgeChance"), .2f, "Default evasion chance");
        Set(reflex, "dodgeChance", 1f);
        b.Grant("evasive-reflex");
        var active = b.player.CurrentShip;
        var feedback = new DealDamageManager();
        int texts = 0;
        feedback.DamageApplied += request => { if (!string.IsNullOrEmpty(request.Text)) texts++; };
        Set(active, "damageFeedback", feedback);
        Check(!active.TryTakeConfiguredDamage(1f) && active.CurrentShieldPoints == 12f, "Direct damage was not dodged");
        Near(active.RunFireRateMultiplier, 7.5f, "Evasive Reflex fire rate");

        var effect = b.player.Effects.ActiveEffects[0];
        typeof(PlayerEffect).GetMethod("Tick", Fields).Invoke(effect, new object[] { 2f });
        Check(!active.TryTakeConfiguredDamage(1f) && texts == 2 && b.player.Effects.ActiveEffects.Count == 1,
            "Second dodge did not refresh the same effect or show feedback");
        Near(effect.RemainingDuration, 5f, "Dodge duration refresh");
        Near(active.RunFireRateMultiplier, 7.5f, "Repeated dodge stacks fire rate");
        long draws = b.f.run.Current.runBuffs.evasionDraws;
        Check(active.TryTakePeriodicDamage(1f) && b.f.run.Current.runBuffs.evasionDraws == draws && texts == 2,
            "Periodic damage triggered evasion");
        b.player.Effects.Remove(PlayerEffectType.EvasiveReflex, PlayerEffectScope.Team);
        Near(active.RunFireRateMultiplier, 6f, "Removing Reflex should restore fire rate");

        var run = b.f.run;
        for (int level = 1; level <= 6; level++)
        {
            while (run.Current.currentWaveIndex + 1 < run.Current.level.waves.Count)
                Check(run.TryCompleteWave(level, run.Current.currentWaveIndex) && !run.ContractExpired, "Contract ended mid-level");
            if (level == 6) break;
            Check(run.TryCompleteWave(level, run.Current.currentWaveIndex) && !run.ContractExpired, "Contract ended early");
            run.EnterBetweenLevels();
            Check(run.TryPrepareNextLevel(out string reason), reason);
        }
        var manager = b.f.Go("Contract smoke test").AddComponent<WaveManager>();
        Set(manager, "infinite", run);
        Set(manager, "runBuffs", b.buffs);
        Set(manager, "playerController", b.player);
        Set(manager, "currentWaveIndex", run.Current.currentWaveIndex);
        Set(manager, "infiniteWaveActive", true);
        foreach (var ship in b.ships)
        {
            Set(ship, "waveManager", manager);
            ship.SetDamageInvulnerableForSeconds(30f);
        }
        int revivals = 0;
        b.player.OnTeamShipsRevived += () => revivals++;
        manager.CompleteCurrentWave();
        Check(manager.IsBattleFinished && run.Current.phase == InfiniteRunPhase.RunDefeated
            && b.ships[0].IsDestroyed && b.ships[1].IsDestroyed && revivals == 0,
            "Sixth level did not force defeat through invulnerability and revival");
    }

    public static void RunBuffCatalogStacksAndIsolation()
    {
        RunBuffPreflight();
        using var f = new Fixture(); f.Start(); using var buffs = new RunBuffManager(f.run);
        string source = JsonUtility.ToJson(f.config);
        Check(buffs.GetAvailableBuffs().Count == 33 && buffs.GetActiveBuffs().Count == 0, "Default catalog/new run is invalid");
        foreach (string id in new[] { "ability-cooldown", "fire-rate", "second-chance" })
            for (int i = 0; i < 2; i++) Check(buffs.TryGrant(id, out _), "Cannot grant " + id);
        Near(buffs.AbilityCooldownMultiplier, 1f / 1.05f, "Cooldown must use additive recovery speed");
        Near(buffs.FireRateMultiplier, 1.08f, "Fire Rate must stack additively");
        Check(buffs.RevivalCharges == 2 && buffs.GetLevel("second-chance") == 2 && buffs.GetActiveBuffs().Count == 3, "Active API lost levels/charges");
        string state = JsonUtility.ToJson(f.run.Current);
        Check(!buffs.TryGrant("unknown", out _) && !buffs.TryGrant("shield-upgrade", out _), "Invalid/unbound grant was accepted");
        Check(JsonUtility.ToJson(f.run.Current) == state && JsonUtility.ToJson(f.config) == source, "Grant mutated source config or failed transaction");
        LevelLoader.SelectLevel(f.config.environment);
        Check(!buffs.TryGrant("fire-rate", out _) && buffs.FireRateMultiplier == 1f && buffs.RevivalCharges == 0, "Buffs leaked into Classic");
    }

    public static void RunBuffRecoveryAndWeaponModifiers()
    {
        using var b = new BuffFixture();
        b.abilities[0].TryActivate(b.ships[0]);
        b.abilities[1].TryActivate(b.ships[1]);
        Near(b.abilities[0].CooldownRemaining, 10f, "Initial cooldown");
        b.Grant("ability-cooldown", 2); b.Grant("fire-rate", 2);
        for (int i = 0; i < 2; i++)
        {
            Near(b.abilities[i].CooldownDuration, 10f / 1.05f, "Cooldown on each hull");
            Near(b.abilities[i].CooldownRemaining, 10f / 1.05f, "In-flight cooldown did not preserve progress");
            Near(b.abilities[i].ExportMetaRecoverySettings().Cooldown, 10f, "Run changed build/meta recovery data");
            var controller = b.ships[i].GetComponent<WeaponController>();
            var weapon = b.f.Go("Run Buff replacement weapon").AddComponent<Weapon>();
            controller.SetReloadMultiplier(.7f); controller.ActivateFireRateMultiplier(2f, 100f);
            controller.RegisterExternalWeapon(weapon);
            Near(controller.GetEffectiveReloadMultiplier(weapon), .7f / (2f * 1.08f), "Modifiers did not compose as intervals");
            Near(controller.BeamVisualTransitionRate, 2f * 1.08f / .7f, "Beam rate does not match fire rate");
            controller.UnregisterExternalWeapon(weapon);
        }
        b.select.SwitchShip();
        Check(b.player.CurrentShip == b.ships[1], "Ship switching failed");
        Near(b.player.CurrentShip.RunFireRateMultiplier, 1.08f, "Switch lost fire rate");
        // Charge and Toggle modes share the same recovery pipeline.
        Set(b.abilities[0], "abilityMode", UltimateAbilityMode.Charges); Set(b.abilities[0], "maxCharges", 2);
        b.abilities[0].RestartRecovery(); b.abilities[0].ReduceCooldown(10f / 1.05f);
        Check(b.abilities[0].CurrentCharges == 1, "Charge recharge ignored Run Cooldown");
        Set(b.abilities[1], "abilityMode", UltimateAbilityMode.Toggle);
        Set(b.abilities[1], "toggleRechargeDuration", 10f); Set(b.abilities[1], "toggleRechargeStartTime", 0f);
        b.abilities[1].RestartRecovery(); b.abilities[1].ReduceCooldown(10f / 1.05f);
        Near(b.abilities[1].ToggleTimeRemaining01, 1f, "Toggle reserve recharge ignored Run Cooldown");
        Check(b.player.RestoreTeamAbilityRecoveryResources(), "Existing instant recovery no longer works");
    }

    public static void RunBuffShieldDeterminism()
    {
        using var b = new BuffFixture();
        var initial = b.f.run.Current.Copy(); var player = b.player.CaptureRunState();
        var random = UnityEngine.Random.state;
        for (int i = 0; i < 5; i++)
        {
            float first = b.ships[0].CurrentShieldPoints, second = b.ships[1].CurrentShieldPoints;
            b.Grant("shield-upgrade");
            float delta0 = b.ships[0].CurrentShieldPoints - first, delta1 = b.ships[1].CurrentShieldPoints - second;
            Check(delta0 + delta1 == 1f && (delta0 == 0f || delta1 == 0f), "Grant must select exactly one team slot");
        }
        string sequence = JsonUtility.ToJson(b.f.run.Current.runBuffs);
        Near(b.ships[0].MaximumShieldPoints + b.ships[1].MaximumShieldPoints, 9f, "Stacked maximum shield");
        Check(JsonUtility.ToJson(random) == JsonUtility.ToJson(UnityEngine.Random.state), "Buff RNG changed Unity global random");
        Check(b.f.run.TryRestore(initial, out _) && b.player.RestoreRunState(player), "Initial restore failed");
        b.buffs.BindTeam(b.player); b.Grant("shield-upgrade", 5);
        Check(JsonUtility.ToJson(b.f.run.Current.runBuffs) == sequence, "Seeded shield targets are not repeatable");
        b.buffs.BindTeam(b.player);
        Near(b.ships[0].MaximumShieldPoints + b.ships[1].MaximumShieldPoints, 9f, "Rebinding applied shield twice");
        Near(b.ships[0].ShipData.GetMetaRuntimeStats(0).MaximumShieldPoints, 2f, "Shield mutated source ShipData");
    }

    public static void RunBuffCheckpointsAndBoundaries()
    {
        using var b = new BuffFixture();
        b.Grant("ability-cooldown", 2); b.Grant("fire-rate", 2); b.Grant("second-chance"); b.Grant("shield-upgrade", 5);
        b.abilities[0].TryActivate(b.ships[0]);
        var snapshot = b.Snapshot();
        Check(b.f.checkpoint.Capture(snapshot), "Buff checkpoint was not saved");
        string payload = JsonUtility.ToJson(snapshot.infinite.runBuffs);
        // Reload the actual persisted payload, including a detached Infinite state and team snapshot.
        b.Grant("fire-rate");
        Check(b.f.checkpoint.TryPrepareContinue(), "Persisted buff run could not resume");
        for (int i = 0; i < 2; i++)
        {
            var saved = b.f.checkpoint.PendingResume;
            Check(b.f.run.TryRestore(saved.infinite, out _) && b.player.RestoreRunState(saved.player), "Repeated restore failed");
            b.buffs.BindTeam(b.player);
            Near(b.ships[0].MaximumShieldPoints + b.ships[1].MaximumShieldPoints, 9f, "Restore doubled/lost shield bonus");
            Near(b.abilities[0].CooldownRemaining, snapshot.player.ships[0].ability.cooldown, "Restore multiplied cooldown twice");
            Check(JsonUtility.ToJson(b.f.run.Current.runBuffs) == payload, "Restore changed buff levels/targets/charges");
        }
        b.f.checkpoint.BeginBattle();
        int count = b.f.run.Current.level.waves.Count;
        for (int i = 0; i < count; i++) Check(b.f.run.TryCompleteWave(1, i), "Cannot complete stage");
        b.f.run.EnterBetweenLevels();
        Check(b.f.checkpoint.Capture(b.Snapshot()), "Between-level buff checkpoint failed");
        Check(b.f.run.TryPrepareNextLevel(out _), "Cannot advance stage");
        Check(JsonUtility.ToJson(b.f.run.Current.runBuffs) == payload, "Stage transition lost buffs");
        Near(b.ships[1].RunAbilityCooldownMultiplier, 1f / 1.05f, "Stage changed recovery");
        Check(b.f.checkpoint.TryPrepareContinue(), "Completed stage checkpoint failed to restore");
        Check(b.f.run.Current.phase == InfiniteRunPhase.BetweenLevels && b.f.run.TryPrepareNextLevel(out _), "Restored boundary replayed completed stage");
        Check(JsonUtility.ToJson(b.f.run.Current.runBuffs) == payload, "Boundary restore changed buffs");
    }

    public static void RunBuffValidationAndReset()
    {
        using var b = new BuffFixture(); b.Grant("shield-upgrade"); b.Grant("second-chance");
        var saved = b.Snapshot();
        saved.infinite.runBuffs.buffs[0].id = "missing-definition";
        Check(!b.f.checkpoint.IsValid(saved), "Unknown buff silently dropped");
        saved = b.Snapshot(); saved.player.ships[0].runBuffShieldBonus += 1;
        Check(!b.f.checkpoint.IsValid(saved), "Inconsistent shield projection accepted");
        saved = b.Snapshot(); saved.infinite.runBuffs.buffs[1].remainingRevives = 99;
        Check(!b.f.checkpoint.IsValid(saved), "Invalid revival charges accepted");
        b.f.run.Finish(false);
        Check(b.buffs.GetActiveBuffs().Count == 0 && b.buffs.RevivalCharges == 0, "Defeat did not clear buffs");
        Near(b.ships[0].MaximumShieldPoints + b.ships[1].MaximumShieldPoints, 4f, "Defeat retained shield projection");
        b.f.Start();
        Check(b.buffs.GetActiveBuffs().Count == 0 && b.buffs.FireRateMultiplier == 1f, "New run did not reset buffs");
        var legacy = b.f.run.Current.Copy(); legacy.runBuffs = null;
        Check(b.f.run.TryRestore(legacy, out _) && b.buffs.GetActiveBuffs().Count == 0, "Old Infinite checkpoint is incompatible");
        Check(b.buffs.TryGrant("fire-rate", out _), "Old restored run cannot receive buffs");
        b.f.run.Finish(true);
        Check(b.buffs.GetLevel("fire-rate") == 0, "Abandon retained buffs");
    }

    public static IEnumerator PlayRunBuffTeamRevival()
    {
        using var b = new BuffFixture();
        // Real weapon visibility/shooting and suppression are exercised across both revivals.
        var testWeapons = new Weapon[2];
        for (int i = 0; i < 2; i++)
        {
            var weaponHost = b.f.Go("Run Buff revival weapon " + i);
            weaponHost.transform.SetParent(b.ships[i].transform);
            testWeapons[i] = weaponHost.AddComponent<RunBuffTestWeapon>();
            testWeapons[i].weaponData = b.f.Asset<WeaponData>();
            var controller = b.ships[i].GetComponent<WeaponController>();
            Set(controller, "soundManager", new SoundManager(null));
            controller.RegisterExternalWeapon(testWeapons[i]);
            weaponHost.SetActive(true);
        }
        b.select.SwitchShip(); b.select.SwitchShip();
        b.Grant("second-chance", 2); b.Grant("fire-rate"); b.Grant("ability-cooldown"); b.Grant("shield-upgrade");
        var go = b.f.Go("Run Buff isolated terminal coordinator");
        var manager = go.AddComponent<WaveManager>(); manager.enabled = false;
        Set(manager, "infinite", b.f.run); Set(manager, "runBuffs", b.buffs); Set(manager, "playerController", b.player);
        Set(manager, "checkpoints", b.f.checkpoint); Set(manager, "enableDebugLogs", false);
        var defeat = b.f.Go("Run Buff forbidden early GameOver"); Set(manager, "GameOver", defeat);
        foreach (var ship in b.ships) Set(ship, "waveManager", manager);
        int revivals = 0; b.player.OnTeamShipsRevived += () => { revivals++; manager.MainHeroIsDead(); };
        yield return null;
        for (int charge = 2; charge > 0; charge--)
        {
            b.player.LockControls(10); b.player.LockShipSwitching(10);
            b.ships[0].GetComponent<WeaponController>().BeginShootingSuppression();
            b.ships[0].Dying();
            Check(b.buffs.RevivalCharges == charge && b.player.CurrentShip == b.ships[1], "Individual ship consumed team revival");
            b.ships[1].Dying();
            Check(b.buffs.RevivalCharges == charge - 1 && !manager.IsBattleFinished && !defeat.activeSelf, "Team revival entered GameOver");
            Check(!b.player.ControlsLocked && !b.player.ShipSwitchLocked, "Revived team retained control/switch locks");
            foreach (var ship in b.ships)
                Check(!ship.IsDestroyed && ship.CurrentHealthPoints == 1 && ship.gameObject.activeInHierarchy && ship.IsDamageInvulnerable, "Ship was not revived with 1 HP and invulnerability");
            var active = b.player.CurrentShip; b.select.SwitchShip();
            Check(b.player.CurrentShip != active && b.player.CurrentShip.IsVisible, "Revived ship cannot be selected/controlled");
            Check(testWeapons[b.player.CurrentShip.RunSlot].TryShootImmediately(), "Selected revived ship cannot shoot");
            Check(!b.player.CurrentShip.TryTakeDamage(1f), "Post-revival damage window is missing");
            manager.MainHeroIsDead();
            Check(!manager.IsBattleFinished && b.buffs.RevivalCharges == charge - 1, "Duplicate team death consumed another charge");
            // Keep team order predictable for the next single-ship death.
            if (b.player.CurrentShip != b.ships[0]) b.select.SwitchShip();
        }
        Check(revivals == 2 && b.buffs.GetLevel("second-chance") == 2, "Revival count/earned level mismatch");
        var spent = b.Snapshot(); Check(b.f.checkpoint.Capture(spent), "Spent charges cannot checkpoint");
        Check(b.f.run.TryRestore(spent.infinite, out _) && b.player.RestoreRunState(spent.player), "Spent charge restore failed"); b.buffs.BindTeam(b.player);
        Check(b.buffs.RevivalCharges == 0, "Checkpoint re-granted consumed revival");
        b.ships[0].Dying(); b.ships[1].Dying();
        Check(manager.IsBattleFinished && defeat.activeSelf && b.f.run.Current.phase == InfiniteRunPhase.RunDefeated, "Exhausted team did not enter existing GameOver");
        Check(!b.f.checkpoint.HasUnfinishedRun && b.buffs.GetActiveBuffs().Count == 0 && manager.CompletionResult == null, "Final defeat retained run or granted victory rewards");
        manager.MainHeroIsDead(); Check(revivals == 2, "Terminal defeat was not idempotent");
        b.f.Start(); Check(b.buffs.RevivalCharges == 0 && b.buffs.GetActiveBuffs().Count == 0, "New run inherited buffs");
    }

    public static IEnumerator PlayRunBuffNestedDeaths()
    {
        using var b = new BuffFixture(); b.Grant("second-chance");
        var host = b.f.Go("Run Buff nested death coordinator");
        var manager = host.AddComponent<WaveManager>(); manager.enabled = false;
        Set(manager, "infinite", b.f.run); Set(manager, "runBuffs", b.buffs); Set(manager, "playerController", b.player);
        foreach (var ship in b.ships) Set(ship, "waveManager", manager);
        int revived = 0; b.player.OnTeamShipsRevived += () => revived++;
        b.ships[0].OnDied += b.ships[1].Dying;
        yield return null;
        b.ships[0].Dying();
        Check(revived == 1 && b.buffs.RevivalCharges == 0 && !manager.IsBattleFinished
            && !b.ships[0].IsDestroyed && !b.ships[1].IsDestroyed, "Nested deaths lost or duplicated team revival");
        // Prevent fixture destruction from looking like voluntary scene navigation.
        Set(manager, "battleFailed", true);
    }
}

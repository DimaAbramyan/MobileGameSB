using System;
using System.Linq;
using UnityEngine;

public static partial class InfiniteModeRegression
{
    public static void SelfAssemblyBattleLifecycle()
    {
        using var b = new BuffFixture();
        var first = b.ships[0];
        var second = b.ships[1];
        b.Grant("hull-upgrade");
        b.Grant(DevilsContractRunBuff.Key);
        b.Grant(GlassCannonRunBuff.Key);
        b.Grant(AdventurerRunBuff.Key);
        float firstBase = first.MaximumHealthPoints;
        float secondBase = second.MaximumHealthPoints;
        b.Grant(SelfAssemblyRunBuff.Key);
        PickUp(499);
        Near(Barrier(first), 0f, "First threshold fired early");
        Near(HudProgress(), 499f / 500f, "First ship HUD");
        float firstHealth = first.CurrentHealthPoints;
        PickUp(1);
        Near(first.MaximumHealthPoints, firstBase, "Self-Assembly changed maximum hull");
        Near(Barrier(first), 1f, "Contract scaled the temporary barrier");
        Near(first.CurrentHealthPoints, firstHealth, "Self-Assembly restored current HP");
        PickUp(1150);
        Near(Barrier(first), 3f, "Large pickup did not trigger twice");
        Near(HudProgress(), .3f, "Large pickup lost the remainder");

        b.select.SwitchShip();
        Near(HudProgress(), 0f, "Second ship inherited the first ship's progress");
        PickUp(450);
        Near(Barrier(second), 0f, "Second ship inherited the first ship's barrier");
        b.Grant(SelfAssemblyRunBuff.Key);
        Check(!b.buffs.TryGrant(SelfAssemblyRunBuff.Key, out _), "Third Self-Assembly rank was granted");
        Near(Barrier(second), 1f, "Rank II did not apply its threshold to existing metal");
        Near(HudProgress(), 50f / 400f, "Rank II HUD");

        b.select.SwitchShip();
        Near(HudProgress(), 150f / 400f, "First ship lost progress on switching");
        first.SetShieldPoints(0f);
        Check(first.TryTakeConfiguredDamage(4f), "Could not exhaust barrier and damage hull");
        b.Grant("metal-bonus");
        b.player.MultiplyMetalDropsForSeconds(2f, 30f);
        PickUp(b.player.GetModifiedMetalDropAmount(125));
        Near(Barrier(first), 1f, "Metal multipliers did not fill the counter");
        Near(HudProgress(), 25f / 400f, "Counter did not use credited metal");
        Check(b.f.wallet.Metal == 2375, "Self-Assembly consumed metal or double-paid a pickup");
        Near((float)typeof(ParentShip).GetProperty("RunWeaponDamageMultiplier", Fields).GetValue(first),
            .9f, "Self-Assembly restored Glass Cannon");

        first.Dying();
        Check(b.select.ReviveDefeatedShips() == 1, "Revival failed");
        Near(Barrier(first), 0f, "Revival restored temporary barrier");
        b.select.SwitchShip();
        var snapshot = b.Snapshot();
        Check(snapshot.player.ships[0].selfAssemblyMetal == 25 && snapshot.player.ships[1].selfAssemblyMetal == 50,
            "Checkpoint did not store independent counters");
        Check(b.f.checkpoint.Capture(snapshot), "Self-Assembly checkpoint was rejected");
        for (int i = 0; i < 2; i++)
        {
            Check(b.f.checkpoint.TryPrepareContinue() && b.player.RestoreRunState(b.f.checkpoint.PendingResume.player),
                "Self-Assembly restore failed");
            b.buffs.BindTeam(b.player);
            Near(first.MaximumHealthPoints, firstBase, "Restore duplicated maximum hull");
            Near(Barrier(second), 1f, "Mid-battle restore lost the temporary barrier");
            Near(first.CurrentHealthPoints, snapshot.player.ships[0].health, "Restore healed the ship");
            Near(HudProgress(), 25f / 400f, "Restore did not refresh the HUD");
        }
        b.f.checkpoint.BeginBattle();
        b.f.run.Current.level.anomalyPlan = AdventurerPlan(1);
        second.RemoveBarrier(ShipBarrierType.Temporary, float.MaxValue);
        CompleteAdventurerBattle(b.f);
        Near(second.MaximumHealthPoints, secondBase, "Self-Assembly changed reserve hull");
        Check(!b.player.Effects.HasEffect(PlayerEffectType.SelfAssembly, PlayerEffectScope.Team), "Battle HUD stayed visible between battles");
        Check(b.f.checkpoint.Capture(b.Snapshot()) && b.f.checkpoint.Read().infinite.levelReward.adventurerMetal > 0,
            "Adventurer reward was not settled");
        var boundary = b.f.checkpoint.Read();
        Check(boundary.player.ships[0].selfAssemblyMetal == 25 && boundary.player.ships[1].selfAssemblyMetal == 50,
            "Victory checkpoint lost either counter or counted Adventurer rewards");
        var saves = new SaveManager(b.f.root);
        var run = new InfiniteRunService(b.f.config, b.f.generator, new TemplateInfiniteWaveSource(b.f.config));
        using var recovery = b.f.CreateCheckpoint(saves, new PlayerResourceWallet(b.f.resources, saves), run, new TeamSave());
        Check(recovery.TryPrepareContinue() && b.player.RestoreRunState(recovery.PendingResume.player),
            "Between-battle counter could not load from disk");
        Check(b.f.run.TryPrepareNextLevel(out _), "Next battle did not start");
        Near(HudProgress(), 25f / 400f, "Next battle lost the saved remainder");
        Near(Barrier(second), 0f, "Between-battle restore revived temporary barriers");
        PickUp(341); // The existing +10% Metal Bonus credits 375.
        Near(Barrier(first), 1f, "New battle did not finish the saved threshold");
        b.f.run.Finish(false);
        Check(b.Snapshot().player.ships.All(ship => ship.selfAssemblyMetal == 0 && ship.selfAssemblyHullBonus == 0f),
            "Defeat retained temporary state");

        static float Barrier(ParentShip ship) => ship.GetBarrier(ShipBarrierType.Temporary);
        float HudProgress() => b.player.Effects.ActiveEffects.Single(effect => effect.Type == PlayerEffectType.SelfAssembly).ProgressNormalized;
        void PickUp(int amount)
        {
            var pickup = b.f.Go("Self-Assembly metal").AddComponent<MetalPickup>();
            pickup.Configure(amount);
            Set(pickup, "resourceWallet", b.f.wallet);
            Set(pickup, "runBuffs", b.buffs);
            Check((bool)typeof(MetalPickup).GetMethod("TryApplyCollection", Fields)
                .Invoke(pickup, new object[] { b.player.CurrentShip }), "Metal pickup failed");
        }
    }

    public static void SelfAssemblyRewardCap()
    {
        using var f = new Fixture();
        var map = f.Asset<InfiniteMapConfig>();
        map.infiniteMode = f.config;
        map.firstAnomalyChance = map.lastAnomalyChance = map.blueprintWeight = map.resourceWeight = 0f;
        foreach (var tier in map.rewardTiers)
        {
            tier.runBuffWeight = tier.rarity == ContentRarity.Epic ? 1f : 0f;
            if (tier.rarity != ContentRarity.Epic) continue;
            Check(tier.runBuffIds.Contains(SelfAssemblyRunBuff.Key), "Self-Assembly is absent from Epic rewards");
            tier.runBuffIds = new[] { SelfAssemblyRunBuff.Key };
        }
        var state = new RunBuffState();
        state.buffs.Add(new RunBuffProgress { id = SelfAssemblyRunBuff.Key, level = 1 });
        var offered = InfiniteMapGenerator.Generate(map, 53, null, null, state);
        Check(offered.nodes.Any(node => node.reward?.runBuffId == SelfAssemblyRunBuff.Key), "Rank II was not offered");
        state.buffs[0].level = 2;
        map.resourceWeight = 1f;
        var capped = InfiniteMapGenerator.Generate(map, 53, null, null, state);
        Check(capped.nodes.All(node => node.reward?.type != InfiniteMapRewardType.RunBuff), "Capped buff remained in the pool");
    }
}

using System.IO;
using UnityEditor;
using UnityEngine;

public static partial class InfiniteModeRegression
{
    public static void AdventurerVictoryAndDefeat()
    {
        RunBuffPreflight();
        for (int anomalies = 0; anomalies <= 5; anomalies++)
        {
            using var f = new Fixture();
            f.config.goldRewardPerLevel = 10;
            f.Start();
            f.run.Current.level.anomalyPlan = AdventurerPlan(anomalies);
            using var buffs = new RunBuffManager(f.run);
            Check(buffs.TryGrant(AdventurerRunBuff.Key, out _)
                && !buffs.TryGrant(AdventurerRunBuff.Key, out _), "Adventurer grant limit");
            Check(f.config.runBuffCatalog.GetAdventurerBonusFraction(f.run.Current.runBuffs,
                f.run.Current.level.anomalyPlan) == .2m * anomalies, "Wrong map reward percentage");
            Check(f.checkpoint.Capture(AdventurerSnapshot(f)), $"Starting checkpoint with {anomalies} anomalies");
            f.checkpoint.BeginBattle();
            Check(buffs.TryCollectMetalPickup(f.wallet, 250, out _), "Metal pickup");
            f.wallet.Add(ResourceKind.Chip, 2);
            Check(f.wallet.Metal == 250 && f.wallet.Gold == 0, "Adventurer credited during battle");
            CompleteAdventurerBattle(f);
            Check(f.checkpoint.Capture(AdventurerSnapshot(f)), "Victory checkpoint");
            var receipt = f.checkpoint.Read().infinite.levelReward;
            Check(receipt.settled && receipt.adventurerMetal == 50 * anomalies
                && receipt.adventurerGold == 2 * anomalies && receipt.baseGold == 10, "Victory receipt mismatch");
            Check(f.wallet.Metal == 250 + 50 * anomalies && f.wallet.Gold == 10 + 2 * anomalies
                && f.wallet.Chip == 2, "Victory wallet mismatch");
        }

        using var defeat = new Fixture();
        defeat.config.goldRewardPerLevel = 10;
        defeat.Start();
        defeat.run.Current.level.anomalyPlan = AdventurerPlan(3);
        using var defeatBuffs = new RunBuffManager(defeat.run);
        Check(defeatBuffs.TryGrant(AdventurerRunBuff.Key, out _), "Defeat setup");
        Check(defeat.checkpoint.Capture(AdventurerSnapshot(defeat)), "Defeat starting checkpoint");
        defeat.checkpoint.BeginBattle();
        Check(defeatBuffs.TryCollectMetalPickup(defeat.wallet, 250, out _), "Defeat pickup");
        Check(defeat.checkpoint.FinishDefeat() && defeat.wallet.Metal == 250 && defeat.wallet.Gold == 0
            && !defeat.checkpoint.HasUnfinishedRun, "Defeat paid Adventurer or removed paid pickups");
    }

    public static void AdventurerCheckpointRetryAndMetalBonus()
    {
        RunBuffPreflight();
        using var f = new Fixture();
        f.config.goldRewardPerLevel = 11;
        f.Start();
        f.run.Current.level.anomalyPlan = AdventurerPlan(3);
        using var buffs = new RunBuffManager(f.run);
        Check(buffs.TryGrant(AdventurerRunBuff.Key, out _) && buffs.TryGrant("metal-bonus", out _), "Buff setup");
        Check(f.checkpoint.Capture(AdventurerSnapshot(f)), "Starting checkpoint");
        f.checkpoint.BeginBattle();
        Check(buffs.TryCollectMetalPickup(f.wallet, 10, out _), "First pickup");
        Check(f.run.TryCompleteWave(1, 0), "First wave");
        Check(f.checkpoint.Capture(AdventurerSnapshot(f)), "Wave checkpoint");
        Check(buffs.TryCollectMetalPickup(f.wallet, 20, out _), "Interrupted pickup");
        Check(f.checkpoint.TryPrepareContinue() && f.wallet.Metal == 11
            && f.run.Current.levelMetalCollected == 11, "Interrupted wave did not roll back counting and credit");
        f.checkpoint.BeginBattle();
        Check(buffs.TryCollectMetalPickup(f.wallet, 19, out _), "Final pickup");
        f.wallet.Add(ResourceKind.Metal, 100);
        Check(f.run.Current.levelMetalCollected == 31 && f.wallet.Metal == 131, "Battle pickup total included other metal");
        CompleteAdventurerBattle(f);
        var boundary = AdventurerSnapshot(f);
        using (var locked = new FileStream(f.saves.ProfilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Check(!f.checkpoint.Capture(boundary) && f.checkpoint.PersistenceStatus == SavePersistenceStatus.PendingRetry,
                "Expected blocked victory persistence");
            Check(!f.checkpoint.Capture(boundary), "Expected blocked retry persistence");
            Check(f.wallet.Metal == 149 && f.wallet.Gold == 17, "Save retry changed or duplicated the rounded payout");
        }
        Check(f.saves.Flush(), "Victory retry did not persist");
        var save = new SaveManager(f.root);
        var wallet = new PlayerResourceWallet(f.resources, save);
        var run = new InfiniteRunService(f.config, f.generator, new TemplateInfiniteWaveSource(f.config));
        using var restored = f.CreateCheckpoint(save, wallet, run, new TeamSave());
        Check(restored.TryPrepareContinue() && run.Current.HasLevelReward, "Victory receipt was not restored");
        Check(restored.Capture(restored.PendingResume) && wallet.Metal == 149 && wallet.Gold == 17,
            "Restoring a victory paid Adventurer twice");
        Check(run.TryPrepareNextLevel(out _) && run.Current.levelMetalCollected == 0 && !run.Current.HasLevelReward,
            "Previous result carried into the next battle");
    }

    private static BattleAnomalyPlan AdventurerPlan(int count)
    {
        if (count == 0) return null;
        var catalog = AssetDatabase.LoadAssetAtPath<BattleAnomalyCatalog>(BattleAnomalyEditorTools.CatalogPath);
        return catalog.Generate(53, count);
    }

    private static WaveCheckpointData AdventurerSnapshot(Fixture f)
    {
        var snapshot = f.Snapshot();
        if (snapshot.infinite.phase == InfiniteRunPhase.Playing && snapshot.infinite.level.anomalyPlan?.HasAnomalies == true)
        {
            var plan = snapshot.infinite.level.anomalyPlan;
            snapshot.anomalies = new BattleAnomalySimulation(plan).Capture();
            if (plan.Find(BattleAnomalyKind.ShieldSuppression) != null)
                snapshot.player.ships[0].shield = 0;
        }
        return snapshot;
    }

    private static void CompleteAdventurerBattle(Fixture f)
    {
        int waveCount = f.run.Current.level.waves.Count;
        for (int wave = f.run.Current.currentWaveIndex; wave < waveCount; wave++)
            Check(f.run.TryCompleteWave(f.run.Current.currentLevelIndex, wave), "Settle wave");
        f.run.EnterBetweenLevels();
    }
}

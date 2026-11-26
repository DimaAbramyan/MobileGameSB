using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.UnityConsent;

namespace Game.Infrastructure.Analytics
{
    // Gameplay observer over the existing consent/SDK adapter; no transport, retries or save transactions.
    public sealed class GameplayAnalytics : IDisposable
    {
        private readonly IAnalyticsService service;
        private readonly ContentCatalogService catalog;
        private readonly Func<double> clock;
        private RunAnalyticsSnapshot run = new(), wave = new();
        private readonly Dictionary<int, string> ships = new();
        private readonly double[] shieldByType = new double[Enum.GetValues(typeof(EnemyDamageType)).Length];
        private readonly double[] hpByType = new double[Enum.GetValues(typeof(EnemyDamageType)).Length];
        private string runId, waveId;
        private int levelId, waveIndex = -1;
        private LevelDifficulty difficulty;
        private bool observing, activeWave, resumed;
        private double runStart, waveStart, nextSwitchEvent, nextAbilityEvent;

        [Zenject.Inject]
        public GameplayAnalytics(IAnalyticsService service, ContentCatalogService catalog)
            : this(service, catalog, () => Time.timeAsDouble) { }
        public GameplayAnalytics(IAnalyticsService service, ContentCatalogService catalog, Func<double> clock)
        {
            this.service = service; this.catalog = catalog; this.clock = clock;
            service.ConsentChanged += ConsentChanged;
            service.StateChanged += StateChanged;
        }
        private bool Allowed
        {
            get { try { return service.CanRecordEvents; } catch { return false; } }
        }
        private bool Collect => observing && Allowed;
        private void Emit(GameplayAnalyticsEvent value)
        {
            if (!Allowed) return;
            try { service.TryRecordGameplayEvent(value); }
            catch { /* Analytics must never interrupt a gameplay operation, including a faulty adapter. */ }
        }
        public void BeginRun(string id, LevelConfig level, SaveData[] loadouts, WaveCheckpointData checkpoint)
        {
            EndObservation();
            if (!Allowed || level == null) return;
            observing = true; runId = id; levelId = level.Id; difficulty = level.Difficulty;
            resumed = checkpoint != null;
            run = checkpoint?.analytics?.IsValid == true ? checkpoint.analytics.Copy() : new RunAnalyticsSnapshot();
            if (resumed)
            {
                run.attempt++;
                if (checkpoint.analytics == null || !checkpoint.analytics.IsValid) run.complete = false;
            }
            runStart = clock(); nextSwitchEvent = nextAbilityEvent = double.NegativeInfinity;
            var equipment = new StringBuilder();
            bool truncated = false;
            if (loadouts != null)
                for (int slot = 0; slot < loadouts.Length; slot++)
                {
                    var loadout = loadouts[slot]; if (loadout == null) continue;
                    string hull = loadout.hullContentId;
                    if (catalog != null && catalog.TryGetHull(hull, loadout.shipId, out var definition)) hull = definition.Id;
                    if (string.IsNullOrEmpty(hull)) hull = "legacy-hull:" + loadout.shipId;
                    ships[slot] = hull;
                    var entry = new StringBuilder().Append(slot).Append(':').Append(hull).Append('[');
                    if (loadout.WeaponData != null)
                        foreach (var weapon in loadout.WeaponData)
                        {
                            if (weapon == null) continue;
                            entry.Append(string.IsNullOrEmpty(weapon.contentId) ? "legacy-weapon:" + weapon.ID : weapon.contentId).Append(',');
                        }
                    entry.Append("]; ");
                    if (equipment.Length + entry.Length <= 900) equipment.Append(entry); else truncated = true;
                }
            Emit(new LevelStartedEvent(runId, levelId, difficulty, run.attempt, resumed, equipment.ToString(), truncated));
        }
        public void CheckpointRestored(WaveCheckpointData checkpoint, bool success)
        {
            if (Allowed && checkpoint != null)
                Emit(new CheckpointResumedEvent(checkpoint, success, checkpoint.analytics?.IsValid == true ? checkpoint.analytics.attempt + 1 : 2));
        }
        public void BeginWave(int index, string id)
        {
            if (!Collect || activeWave) return;
            waveIndex = index; waveId = id; activeWave = true; wave = new RunAnalyticsSnapshot(); waveStart = clock();
            Array.Clear(shieldByType, 0, shieldByType.Length); Array.Clear(hpByType, 0, hpByType.Length);
        }
        public void FinishWave(bool success)
        {
            if (!Collect || !activeWave) return;
            activeWave = false;
            if (success) run.completedWaves++;
            var types = new StringBuilder();
            for (int i = 0; i < hpByType.Length; i++)
                if (shieldByType[i] > 0 || hpByType[i] > 0)
                    types.Append(i).Append(':').Append(shieldByType[i].ToString("0.###", CultureInfo.InvariantCulture))
                        .Append('/').Append(hpByType[i].ToString("0.###", CultureInfo.InvariantCulture)).Append(';');
            Emit(new WaveFinishedEvent(runId, levelId, difficulty, run.attempt, resumed, waveIndex, waveId,
                success, wave, Math.Max(0, clock() - waveStart), true, types.ToString()));
        }
        public void FinishRun(BattleAnalyticsOutcome outcome)
        {
            if (!Collect) { EndObservation(); return; }
            if (outcome == BattleAnalyticsOutcome.Defeat) FinishWave(false);
            var final = Capture();
            observing = false;
            Emit(new LevelFinishedEvent(runId, levelId, difficulty, run.attempt, resumed, outcome,
                run.completedWaves, final, final.duration, final.complete));
            EndObservation();
        }
        public RunAnalyticsSnapshot Capture()
        {
            if (!Collect) return null;
            var snapshot = run.Copy(); snapshot.duration += Math.Max(0, clock() - runStart); return snapshot;
        }
        public void Damage(float shield, float hp, EnemyDamageType type)
        {
            if (!Collect || !activeWave) return;
            double s = float.IsFinite(shield) ? Math.Max(0, shield) : 0;
            double h = float.IsFinite(hp) ? Math.Max(0, hp) : 0;
            run.shieldDamage += s; run.hpDamage += h; wave.shieldDamage += s; wave.hpDamage += h;
            int index = (int)type;
            if (index >= 0 && index < hpByType.Length) { shieldByType[index] += s; hpByType[index] += h; }
        }
        public void MetalCollected(int amount)
        {
            if (!Collect || !activeWave || amount <= 0) return;
            run.metal += amount; wave.metal += amount;
        }
        private string ShipId(int slot) => ships.TryGetValue(slot, out var id) ? id : "unknown";
        public void ShipSwitched(int from, int to)
        {
            if (!Collect || !activeWave || from < 0 || to < 0 || from == to) return;
            run.shipSwitches++; wave.shipSwitches++;
            // Exact totals are retained even when rapid input suppresses individual events.
            double now = clock(); if (now < nextSwitchEvent) return; nextSwitchEvent = now + 1;
            Emit(new ShipSwitchedEvent(runId, levelId, difficulty, run.attempt, resumed, waveIndex, ShipId(from), ShipId(to)));
        }
        public void AbilityUsed(int slot)
        {
            if (!Collect || !activeWave || slot < 0) return;
            run.abilityUses++; wave.abilityUses++;
            double now = clock(); if (now < nextAbilityEvent) return; nextAbilityEvent = now + 1;
            string ship = ShipId(slot);
            Emit(new AbilityUsedEvent(runId, levelId, difficulty, run.attempt, resumed, waveIndex, ship, ship + ":active"));
        }
        public void ItemUnlocked(CraftContentDefinition item, SavePersistenceStatus status)
        { if (Allowed && item != null && status != SavePersistenceStatus.ReadOnly) Emit(new ItemUnlockedEvent(item, status)); }
        public void ItemUpgraded(CraftContentDefinition item, int level, ContentPrice cost, SavePersistenceStatus status)
        { if (Allowed && item != null && status != SavePersistenceStatus.ReadOnly) Emit(new ItemUpgradedEvent(item, level, cost, status)); }
        public void WishlistChanged(CraftContentDefinition item, bool tracked, SavePersistenceStatus status)
        { if (Allowed && item != null && status != SavePersistenceStatus.ReadOnly) Emit(new WishlistChangedEvent(item, tracked, status)); }
        public void FragmentsGranted(FragmentRewardReceipt receipt, string source, SavePersistenceStatus status)
        {
            if (!Allowed || receipt == null || status == SavePersistenceStatus.ReadOnly || catalog == null) return;
            foreach (var award in receipt.awards)
            {
                if (award.amount <= 0) continue;
                CraftContentDefinition item = null;
                if (catalog.TryGetHull(award.contentId, out var hull)) item = hull;
                else if (catalog.TryGetWeapon(award.contentId, out var weapon)) item = weapon;
                if (item != null) Emit(new FragmentRewardGrantedEvent(item, award.amount, source, status));
            }
        }
        public void CheckpointAbandoned(WaveCheckpointData checkpoint, int interruptedWaveMetal)
        {
            if (!Allowed || checkpoint == null) return;
            Emit(new CheckpointAbandonedEvent(checkpoint));
            var stats = checkpoint.analytics?.IsValid == true ? checkpoint.analytics.Copy() : new RunAnalyticsSnapshot();
            stats.metal += Math.Max(0, interruptedWaveMetal);
            // Process termination gives no reliable duration/damage for the interrupted wave.
            Emit(new LevelFinishedEvent(checkpoint.runId, checkpoint.levelId, checkpoint.difficulty, stats.attempt,
                true, BattleAnalyticsOutcome.Abandoned, stats.completedWaves, stats, stats.duration, false));
        }
        public void TutorialStepCompleted(string step, int version)
        { if (Allowed && !string.IsNullOrEmpty(step)) Emit(new TutorialStepCompletedEvent(step, version)); }
        public void EndObservation()
        {
            observing = activeWave = false; run = new RunAnalyticsSnapshot(); wave = new RunAnalyticsSnapshot(); ships.Clear();
            Array.Clear(shieldByType, 0, shieldByType.Length); Array.Clear(hpByType, 0, hpByType.Length);
        }
        private void ConsentChanged(ConsentStatus status) { if (status != ConsentStatus.Granted) EndObservation(); }
        private void StateChanged(AnalyticsInitializationState state) { if (state != AnalyticsInitializationState.Ready) EndObservation(); }
        public void Dispose()
        { service.ConsentChanged -= ConsentChanged; service.StateChanged -= StateChanged; EndObservation(); }
    }
}

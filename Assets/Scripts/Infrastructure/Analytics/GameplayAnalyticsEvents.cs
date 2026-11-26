using System;
using Unity.Services.Analytics;

namespace Game.Infrastructure.Analytics
{
    public enum BattleAnalyticsOutcome { Victory, Defeat, Abandoned }

    // Constructors are the only writers: parameter names and SDK types are shared by all call sites.
    public abstract class GameplayAnalyticsEvent : Event
    {
        protected GameplayAnalyticsEvent(string name) : base(name) { }
        protected void Run(string runId, int levelId, LevelDifficulty difficulty, int attempt, bool resumed)
        {
            SetParameter("run_id", runId);
            SetParameter("level_id", levelId);
            SetParameter("difficulty", difficulty.ToString().ToLowerInvariant());
            SetParameter("attempt_count", attempt);
            SetParameter("is_resumed", resumed);
        }
        protected void Totals(RunAnalyticsSnapshot stats, double duration, bool complete)
        {
            SetParameter("duration_seconds", duration);
            SetParameter("shield_damage", stats.shieldDamage);
            SetParameter("hp_damage", stats.hpDamage);
            SetParameter("ship_switches", stats.shipSwitches);
            SetParameter("ability_uses", stats.abilityUses);
            SetParameter("metal_collected", stats.metal);
            SetParameter("metrics_complete", complete);
        }
        protected void Item(CraftContentDefinition item)
        {
            SetParameter("item_id", item.Id);
            SetParameter("item_category", item is HullContentDefinition ? "hull" : "weapon");
            SetParameter("item_rarity", item.Rarity.ToString().ToLowerInvariant());
        }
    }
    public sealed class LevelStartedEvent : GameplayAnalyticsEvent
    {
        public LevelStartedEvent(string id, int level, LevelDifficulty difficulty, int attempt, bool resumed,
            string equipment, bool truncated) : base("level_started")
        {
            Run(id, level, difficulty, attempt, resumed);
            SetParameter("equipment", equipment);
            SetParameter("equipment_truncated", truncated);
        }
    }
    public sealed class LevelFinishedEvent : GameplayAnalyticsEvent
    {
        public LevelFinishedEvent(string id, int level, LevelDifficulty difficulty, int attempt, bool resumed,
            BattleAnalyticsOutcome outcome, int waves, RunAnalyticsSnapshot stats, double duration, bool complete)
            : base("level_finished")
        {
            Run(id, level, difficulty, attempt, resumed);
            Totals(stats, duration, complete);
            SetParameter("battle_result", outcome.ToString().ToLowerInvariant());
            SetParameter("completed_waves", waves);
        }
    }
    public sealed class WaveFinishedEvent : GameplayAnalyticsEvent
    {
        public WaveFinishedEvent(string id, int level, LevelDifficulty difficulty, int attempt, bool resumed,
            int wave, string waveId, bool success, RunAnalyticsSnapshot stats, double duration, bool complete,
            string damageTypes) : base("wave_finished")
        {
            Run(id, level, difficulty, attempt, resumed);
            Totals(stats, duration, complete);
            SetParameter("wave_index", wave);
            SetParameter("wave_id", waveId);
            SetParameter("wave_result", success ? "cleared" : "defeat");
            SetParameter("damage_by_type", damageTypes);
        }
    }
    public sealed class ShipSwitchedEvent : GameplayAnalyticsEvent
    {
        public ShipSwitchedEvent(string id, int level, LevelDifficulty difficulty, int attempt, bool resumed,
            int wave, string from, string to) : base("ship_switched")
        {
            Run(id, level, difficulty, attempt, resumed);
            SetParameter("wave_index", wave); SetParameter("from_ship_id", from); SetParameter("to_ship_id", to);
        }
    }
    public sealed class AbilityUsedEvent : GameplayAnalyticsEvent
    {
        public AbilityUsedEvent(string id, int level, LevelDifficulty difficulty, int attempt, bool resumed,
            int wave, string ship, string ability) : base("ability_used")
        {
            Run(id, level, difficulty, attempt, resumed);
            SetParameter("wave_index", wave); SetParameter("ship_id", ship); SetParameter("ability_id", ability);
        }
    }
    public sealed class CheckpointResumedEvent : GameplayAnalyticsEvent
    {
        public CheckpointResumedEvent(WaveCheckpointData checkpoint, bool success, int attempt) : base("checkpoint_resumed")
        {
            Run(checkpoint.runId, checkpoint.levelId, checkpoint.difficulty, attempt, true);
            SetParameter("wave_index", checkpoint.waveIndex); SetParameter("wave_id", checkpoint.waveName);
            SetParameter("completed_waves", checkpoint.waveIndex); SetParameter("restore_success", success);
        }
    }
    public sealed class CheckpointAbandonedEvent : GameplayAnalyticsEvent
    {
        public CheckpointAbandonedEvent(WaveCheckpointData checkpoint) : base("checkpoint_abandoned")
        {
            Run(checkpoint.runId, checkpoint.levelId, checkpoint.difficulty, checkpoint.analytics?.attempt ?? 1, true);
            SetParameter("wave_index", checkpoint.waveIndex); SetParameter("wave_id", checkpoint.waveName);
            SetParameter("completed_waves", checkpoint.waveIndex);
        }
    }
    public sealed class ItemUnlockedEvent : GameplayAnalyticsEvent
    {
        public ItemUnlockedEvent(CraftContentDefinition item, SavePersistenceStatus persistence) : base("item_unlocked")
        {
            Item(item); SetParameter("fragment_amount", item.FragmentUnlockCost);
            SetParameter("reward_source", "hangar"); SetParameter("persistence_status", persistence.ToString());
        }
    }
    public sealed class ItemUpgradedEvent : GameplayAnalyticsEvent
    {
        public ItemUpgradedEvent(CraftContentDefinition item, int level, ContentPrice cost, SavePersistenceStatus persistence)
            : base("item_upgraded")
        {
            Item(item); SetParameter("upgrade_level", level);
            SetParameter("metal_cost", cost.Metal); SetParameter("chip_cost", cost.Cores);
            SetParameter("persistence_status", persistence.ToString());
        }
    }
    public sealed class FragmentRewardGrantedEvent : GameplayAnalyticsEvent
    {
        public FragmentRewardGrantedEvent(CraftContentDefinition item, int amount, string source,
            SavePersistenceStatus persistence) : base("fragment_reward_granted")
        {
            Item(item); SetParameter("fragment_amount", amount); SetParameter("reward_source", source);
            SetParameter("persistence_status", persistence.ToString());
        }
    }
    public sealed class WishlistChangedEvent : GameplayAnalyticsEvent
    {
        public WishlistChangedEvent(CraftContentDefinition item, bool tracked, SavePersistenceStatus persistence)
            : base("wishlist_changed")
        {
            Item(item); SetParameter("is_wishlisted", tracked); SetParameter("persistence_status", persistence.ToString());
        }
    }
    public sealed class TutorialStepCompletedEvent : GameplayAnalyticsEvent
    {
        public TutorialStepCompletedEvent(string step, int version) : base("tutorial_step_completed")
        { SetParameter("tutorial_step_id", step); SetParameter("tutorial_version", version); }
    }

    // Optional telemetry only. Absence or invalid data never prevents gameplay checkpoint restoration.
    [Serializable]
    public sealed class RunAnalyticsSnapshot
    {
        public int attempt = 1, shipSwitches, abilityUses, metal, completedWaves;
        public double duration, shieldDamage, hpDamage;
        public bool complete = true;
        public RunAnalyticsSnapshot Copy() => (RunAnalyticsSnapshot)MemberwiseClone();
        public bool IsValid => attempt > 0 && shipSwitches >= 0 && abilityUses >= 0 && metal >= 0 && completedWaves >= 0
            && double.IsFinite(duration) && duration >= 0 && double.IsFinite(shieldDamage) && shieldDamage >= 0
            && double.IsFinite(hpDamage) && hpDamage >= 0;
    }
}

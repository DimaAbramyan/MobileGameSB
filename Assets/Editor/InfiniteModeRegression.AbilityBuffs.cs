using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static partial class InfiniteModeRegression
{
    public static void AbilityBuffsChargesDamageAndRestore()
    {
        using var b = new BuffFixture();
        Check(!b.buffs.TryGrant(ExtraChargeRunBuff.Key, out _) && !b.buffs.TryGrant(AbilityDamageRunBuff.Key, out _),
            "Incompatible team was allowed to take an ability buff");
        var charge = b.abilities[0];
        Set(charge, "abilityMode", UltimateAbilityMode.Charges);
        Set(charge, "maxCharges", 2);
        Set(charge, "currentCharges", 1);
        Set(charge, "cooldownTimer", 5f);
        b.Grant(ExtraChargeRunBuff.Key);
        Check(charge.MaxCharges == 3 && charge.CurrentCharges == 2, "First charge grant");
        Near(charge.CooldownRemaining, 5f, "Charge grant changed the ongoing recharge");
        b.Grant("ability-cooldown");
        b.Grant(ExtraChargeRunBuff.Key);
        Check(charge.MaxCharges == 4 && charge.CurrentCharges == 3, "Second charge grant");
        Near(charge.CooldownDuration, 10f / 1.025f, "Charge grant changed recharge duration");
        Near(charge.CooldownRemaining, 5f / 1.025f, "Cooldown buff did not preserve progress");
        Check(b.abilities[1].MaxCharges == 1, "Non-charge ability received additional charges");

        var blade = b.ships[1].gameObject.AddComponent<CreateBladeAbility>();
        Set(b.ships[1], "activeAbility", blade);
        float baseDamage = MaterializedBladeTrail.GetDamage(10f, b.ships[1], 1f);
        b.Grant(AbilityDamageRunBuff.Key);
        Near(MaterializedBladeTrail.GetDamage(10f, b.ships[1], 1f), baseDamage * 1.08f, "First ability damage grant");
        b.Grant(AbilityDamageRunBuff.Key);
        Near(MaterializedBladeTrail.GetDamage(10f, b.ships[1], 1f), baseDamage * 1.16f, "Second ability damage grant");
        Near(b.ships[0].GetRunOutgoingDamageMultiplier(EnemyDamageType.Kinetick), 1f, "Ordinary damage inherited ability bonus");

        var late = b.abilities[1];
        Set(late, "abilityMode", UltimateAbilityMode.Charges);
        Check(late.MaxCharges == 3 && late.CurrentCharges == 3, "Late ability missed the existing extra charges");
        var snapshot = JsonUtility.FromJson<WaveCheckpointData>(JsonUtility.ToJson(b.Snapshot()));
        Check(b.f.checkpoint.IsValid(snapshot), "Ability buff checkpoint was rejected");
        b.select.SwitchShip();
        Check(charge.CurrentCharges == 3, "Ship switch applied the extra charges a second time");
        b.ships[0].Dying();
        Check(b.ships[0].IsDestroyed && b.select.ReviveDefeatedShips() == 1, "Charge ship was not revived");
        Check(charge.CurrentCharges == 0 && charge.MaxCharges == 4, "Revival lost max charges or refilled spent charges");
        charge.RestoreAllRecoveryResources();
        Check(charge.CurrentCharges == 4, "Full recovery ignored extra charges");
        for (int i = 0; i < 2; i++)
        {
            Check(b.f.run.TryRestore(snapshot.infinite, out _) && b.player.RestoreRunState(snapshot.player),
                "Restore of the buff stack failed");
            b.buffs.BindTeam(b.player);
            Check(charge.CurrentCharges == 3 && charge.MaxCharges == 4, "Restore reapplied charges");
            Near(charge.CooldownRemaining, 5f / 1.025f, "Restore reapplied cooldown modifier");
            Near(MaterializedBladeTrail.GetDamage(10f, b.ships[1], 1f), baseDamage * 1.16f, "Restore reapplied damage modifier");
        }
        b.f.run.Finish(false);
        Check(charge.CurrentCharges == 1 && charge.MaxCharges == 2, "Run end retained extra charges");
        Near(MaterializedBladeTrail.GetDamage(10f, b.ships[1], 1f), baseDamage, "Run end retained ability damage");
    }

    public static void AbilityBuffsMapFiltering()
    {
        var config = ScriptableObject.CreateInstance<InfiniteMapConfig>();
        var mode = ScriptableObject.CreateInstance<InfiniteModeConfig>();
        try
        {
            config.infiniteMode = mode;
            config.firstAnomalyChance = config.lastAnomalyChance = 0f;
            config.blueprintWeight = 0f;
            config.resourceWeight = 1f;
            config.runBuffWeight = 1000f;
            foreach (var tier in config.rewardTiers) tier.runBuffWeight = 0f;
            var blade = Ability("Blade");
            var prism = Ability("Prism");
            var shield = Ability("Shield");
            Check(blade.AbilityMode == UltimateAbilityMode.Charges && blade.DealsActiveAbilityDamage
                && prism.DealsActiveAbilityDamage && !shield.DealsActiveAbilityDamage, "Unexpected authored compatibility");

            foreach (string id in new[] { ExtraChargeRunBuff.Key, AbilityDamageRunBuff.Key })
            {
                Check(mode.runBuffCatalog.TryGet(id, out var definition), "Ability buff is missing.");
                var tier = config.rewardTiers.Single(entry => entry.rarity == definition.Rarity);
                Check(tier.runBuffIds.Contains(id), "Ability buff is in the wrong reward tier.");
                tier.runBuffWeight = 1f;
                tier.runBuffIds = new[] { id };
                var empty = InfiniteMapGenerator.Generate(config, 53, shield, null);
                Check(empty.nodes.All(n => n.reward == null || n.reward.type == InfiniteMapRewardType.Resources),
                    "Ineligible reward appeared");
                config.resourceWeight = 0f;
                var eligible = InfiniteMapGenerator.Generate(config, 53, shield, id == ExtraChargeRunBuff.Key ? blade : prism);
                Check(eligible.nodes.Length == empty.nodes.Length && eligible.nodes.All(n => n.reward == null
                    || n.reward.runBuffId == id && n.reward.rarity == definition.Rarity),
                    "Eligible reward was excluded or had the wrong rarity");
                config.resourceWeight = 1f;
                if (id == ExtraChargeRunBuff.Key)
                {
                    var state = new RunBuffState();
                    state.buffs.Add(new RunBuffProgress { id = OverclockRunBuff.Key, level = 1 });
                    config.resourceWeight = 0f;
                    var overclocked = InfiniteMapGenerator.Generate(config, 53, shield, null, state);
                    Check(overclocked.nodes.All(n => n.reward == null || n.reward.runBuffId == id), "Overclock did not enable Extra Charge.");
                    state.buffs.Add(new RunBuffProgress { id = id, level = 3 });
                    config.resourceWeight = 1f;
                    var capped = InfiniteMapGenerator.Generate(config, 53, shield, null, state);
                    Check(capped.nodes.All(n => n.reward == null || n.reward.type == InfiniteMapRewardType.Resources), "Capped Extra Charge appeared.");
                }
                tier.runBuffWeight = 0f;
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(mode); UnityEngine.Object.DestroyImmediate(config); }

        ActiveAbility Ability(string name) => AssetDatabase.LoadAssetAtPath<HullContentDefinition>(
            $"Assets/GameContent/Hulls/Data/{name}Content.asset").GameplayPrefab.GetComponent<ParentShip>().ActiveAbility;
    }
}

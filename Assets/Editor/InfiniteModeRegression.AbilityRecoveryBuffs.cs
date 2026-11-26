using System.Collections;
using UnityEngine;

public static partial class InfiniteModeRegression
{
    public static void AbilityRecoveryBuffsOrdinaryAndCharges()
    {
        using var b = new BuffFixture();
        var regular = b.abilities[0];
        var charged = b.abilities[1];
        Set(charged, "abilityMode", UltimateAbilityMode.Charges);
        Set(charged, "maxCharges", 3);
        Set(charged, "currentCharges", 3);
        Set(charged, "cooldown", 20f);
        b.Grant(OverdriveRunBuff.Key);
        b.Grant(EnergyExchangeRunBuff.Key);
        b.Grant("fire-rate");
        b.Grant(GlassCannonRunBuff.Key);
        Check(!b.buffs.TryGrant(OverdriveRunBuff.Key, out _) && !b.buffs.TryGrant(EnergyExchangeRunBuff.Key, out _),
            "Recovery buffs may only be granted once");

        var first = b.ships[0];
        var second = b.ships[1];
        Near(Overdrive(first), 1f, "Fully recovered ordinary ability");
        Near(Overdrive(second), 1f, "Fully charged ability");
        regular.TryActivate(first);
        Near(charged.CooldownRemaining, 0f, "An exchange was banked on a full target");
        Near(Overdrive(first), 1.15f, "Ordinary cooldown did not start Overdrive");
        Near(first.RunFireRateMultiplier, 1.04f, "Overdrive was applied to the base fire-rate modifier");
        Near((float)typeof(ParentShip).GetProperty("RunWeaponDamageMultiplier", Fields).GetValue(first), 1.3f,
            "Overdrive changed Glass Cannon");

        b.select.SwitchShip();
        charged.TryActivate(second);
        Near(regular.CooldownRemaining, 9.5f, "Charged source should reduce the ordinary receiver by 5%");
        Near(charged.CooldownRemaining, 20f, "Full target had carried a previous reduction");
        Check(charged.CurrentCharges == 2, "Expected available charges during recovery");
        Near(Overdrive(second), 1.15f, "A partially charged ship needs Overdrive");
        regular.TryActivate(first);
        Near(charged.CooldownRemaining, 20f, "Rejected activation exchanged energy");

        regular.RestoreAllRecoveryResources();
        b.select.SwitchShip();
        regular.TryActivate(first);
        Near(charged.CooldownRemaining, 16f, "Ordinary source should reduce the nearest charge by 20%");
        charged.TryActivate(second);
        Near(Overdrive(second), 1.15f, "More missing charges stacked Overdrive");
        TickAbility(charged, 16f);
        Near(Overdrive(second), 1.15f, "Recovery ended before the last charge");
        TickAbility(charged, 20f);
        Near(Overdrive(second), 1f, "Full charges retained Overdrive");
        Near(Overdrive(first), 1.15f, "Other ship's recovery changed Overdrive");
        b.f.run.Finish(false);
        Near(Overdrive(first), 1f, "Overdrive remained after run end");
    }

    public static void AbilityRecoveryBuffsOverclockAndRestore()
    {
        foreach (bool overclockFirst in new[] { false, true })
        {
            using var b = new BuffFixture();
            var converted = b.abilities[0];
            var natural = b.abilities[1];
            Set(natural, "abilityMode", UltimateAbilityMode.Charges);
            Set(natural, "maxCharges", 3);
            Set(natural, "currentCharges", 3);
            Set(natural, "cooldown", 20f);
            if (overclockFirst) b.Grant(OverclockRunBuff.Key);
            b.Grant(ExtraChargeRunBuff.Key);
            b.Grant("ability-cooldown");
            b.Grant(OverdriveRunBuff.Key);
            b.Grant(EnergyExchangeRunBuff.Key);
            if (!overclockFirst) b.Grant(OverclockRunBuff.Key);

            natural.TryActivate(b.ships[1]);
            converted.TryActivate(b.ships[0]);
            Check(converted.MaxCharges == 3 && natural.MaxCharges == 4, "Extra Charge capacity changed");
            Near(natural.CooldownRemaining, 20f / 1.025f * .95f, "Converted source used the wrong exchange rate");
            Near(natural.ActivationIntervalRemaining, 1f, "Exchange shortened the receiver's use interval");
            Near(Overdrive(b.ships[0]), 1.15f, "Converted ability did not start Overdrive");
            converted.TryActivate(b.ships[0]);
            Near(natural.CooldownRemaining, 20f / 1.025f * .95f, "Blocked interval procced Exchange");

            var snapshot = JsonUtility.FromJson<WaveCheckpointData>(JsonUtility.ToJson(b.Snapshot()));
            Check(b.f.checkpoint.IsValid(snapshot), "Ability recovery snapshot rejected");
            for (int i = 0; i < 2; i++)
            {
                Check(b.f.run.TryRestore(snapshot.infinite, out _) && b.player.RestoreRunState(snapshot.player), "Snapshot restore failed");
                b.buffs.BindTeam(b.player);
                Near(natural.CooldownRemaining, 20f / 1.025f * .95f, "Restore re-applied the exchange");
                Near(Overdrive(b.ships[0]), 1.15f, "Restored Overdrive was missing or duplicated");
            }

            TickAbility(converted, 1.05f);
            converted.TryActivate(b.ships[0]);
            Near(natural.CooldownRemaining, 20f / 1.025f * .95f * .95f, "Second successful activation used the wrong remaining time");
            var level = b.f.run.Current.level;
            for (int i = 0; i < level.waves.Count; i++)
                Check(b.f.run.TryCompleteWave(level.levelIndex, i), "Advance wave");
            b.f.run.EnterBetweenLevels();
            Check(b.f.run.TryPrepareNextLevel(out string reason), reason);
            Check(b.buffs.GetLevel(OverdriveRunBuff.Key) == 1 && b.buffs.GetLevel(EnergyExchangeRunBuff.Key) == 1,
                "Battle transition lost run buffs");
        }
    }

    public static IEnumerator AbilityRecoveryBuffsHeldPhase()
    {
        using var b = new BuffFixture();
        var ship = b.ships[0];
        var phantom = ship.gameObject.AddComponent<PhantomPhaseActiveAbility>();
        Set(ship, "activeAbility", phantom);
        Set(phantom, "abilityMode", UltimateAbilityMode.Toggle);
        Set(phantom, "cooldown", .75f);
        Set(phantom, "enableKeyboardTestInput", false);
        Set(phantom, "hideVisuals", false);
        Set(phantom, "purgeProjectilesWhenReappearing", false);
        b.Grant(OverdriveRunBuff.Key);
        b.Grant(EnergyExchangeRunBuff.Key);

        var partner = b.abilities[1];
        partner.RestartRecovery();
        phantom.TryActivate(ship);
        Near(partner.CooldownRemaining, 8f, "Holding began with the wrong exchange rate");
        TickAbility(phantom, 1f);
        Near(Overdrive(ship), 1f, "Spending reserve should not count as recovering it");
        phantom.TryRelease(ship);
        Near(Overdrive(ship), 1.15f, "Released phase did not start reserve Overdrive");
        partner.RestoreAllRecoveryResources();
        partner.TryActivate(b.ships[1]);
        Near(phantom.CooldownRemaining, .6f, "Exchange did not advance the released phase gate");
        Near(phantom.ToggleTimeRemaining, 2.2f, "Exchange did not advance the released phase reserve");

        b.Grant(OverclockRunBuff.Key);
        phantom.TryActivate(ship);
        Check(phantom.CurrentCharges == 1 && phantom.IsToggleActive, "Overclock did not charge the held phase");
        Near(Overdrive(ship), 1f, "Paused charge recovery triggered Overdrive");
        phantom.TryRelease(ship);
        Near(Overdrive(ship), 1.15f, "Released charged phase did not start Overdrive");
        yield return null;
    }

    private static float Overdrive(ParentShip ship) => (float)typeof(ParentShip)
        .GetProperty("RunOverdriveMultiplier", Fields).GetValue(ship);
}

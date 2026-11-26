using System.Collections;
using UnityEngine;

public static partial class InfiniteModeRegression
{
    private static void TickAbility(ActiveAbility ability, float seconds)
        => typeof(ActiveAbility).GetMethod("UpdateRecovery", Fields).Invoke(ability, new object[] { seconds });

    public static void OverclockOrderingAndCheckpoint()
    {
        foreach (bool overclockFirst in new[] { false, true })
        {
            using var b = new BuffFixture();
            var converted = b.abilities[0];
            var native = b.abilities[1];
            Set(converted, "cooldown", 20f);
            Set(native, "abilityMode", UltimateAbilityMode.Charges);
            Set(native, "maxCharges", 3);
            Set(native, "currentCharges", 1);
            Set(native, "cooldownTimer", 5f);
            if (overclockFirst) b.Grant(OverclockRunBuff.Key);
            b.Grant(ExtraChargeRunBuff.Key);
            b.Grant("ability-cooldown");
            if (!overclockFirst) b.Grant(OverclockRunBuff.Key);
            Check(!b.buffs.TryGrant(OverclockRunBuff.Key, out _), "Overclock was awarded twice");
            Check(converted.AbilityMode == UltimateAbilityMode.Charges && converted.MaxCharges == 3
                && converted.CurrentCharges == 3, "Converted ability did not inherit Extra Charge");
            Check(native.MaxCharges == 4 && native.CurrentCharges == 2, "Native charge state was reset");
            Near(native.CooldownRemaining, 5f / 1.025f, "Native charge recovery lost progress");
            Near(converted.CooldownDuration, 20f / 1.025f, "Converted charge cooldown");
            Near(native.CooldownDuration, 10f / 1.025f, "Native charge cooldown");

            converted.TryActivate(b.ships[0]);
            converted.TryActivate(b.ships[0]);
            Check(converted.CurrentCharges == 2, "Repeated activation bypassed the interval");
            Near(converted.ActivationIntervalRemaining, 1f, "Configured activation interval");
            TickAbility(converted, .4f);
            var snapshot = JsonUtility.FromJson<WaveCheckpointData>(JsonUtility.ToJson(b.Snapshot()));
            Check(b.f.checkpoint.IsValid(snapshot), "Overclock checkpoint was rejected");

            TickAbility(converted, .61f);
            converted.TryActivate(b.ships[0]);
            Check(converted.CurrentCharges == 1, "Available charge was gated by recovery");
            Near(converted.CooldownRemaining, 20f / 1.025f - 1.01f, "Second activation restarted the charge refill");
            TickAbility(converted, 19f);
            Check(converted.CurrentCharges == 2, "Recovery did not yield one charge");
            TickAbility(converted, 20f);
            TickAbility(converted, 20f);
            Check(converted.CurrentCharges == converted.MaxCharges, "Charge count exceeded capacity");

            for (int i = 0; i < 2; i++)
            {
                Check(b.f.run.TryRestore(snapshot.infinite, out _) && b.player.RestoreRunState(snapshot.player),
                    "Checkpoint restore failed");
                b.buffs.BindTeam(b.player);
                Check(converted.CurrentCharges == 2, "Restore granted extra charges twice");
                Near(converted.ActivationIntervalRemaining, .6f, "Restore lost activation interval");
                Near(converted.CooldownRemaining, 20f / 1.025f - .4f, "Restore lost refill progress");
            }
            b.select.SwitchShip();
            b.ships[0].Dying();
            Check(b.select.ReviveDefeatedShips() == 1 && converted.CurrentCharges == 0 && converted.MaxCharges == 3,
                "Revival lost Overclock or granted free charges");
            b.f.run.Finish(false);
            Check(converted.AbilityMode == UltimateAbilityMode.Active && native.MaxCharges == 3,
                "Run end retained modified recovery stats");
            Near(converted.CooldownDuration, 20f, "Run end retained cooldown reduction");
        }
    }

    public static IEnumerator OverclockPhantomPhase()
    {
        using var b = new BuffFixture();
        var ship = b.ships[0];
        var phantom = ship.gameObject.AddComponent<PhantomPhaseActiveAbility>();
        Set(ship, "activeAbility", phantom);
        Set(phantom, "abilityMode", UltimateAbilityMode.Toggle);
        Set(phantom, "cooldown", .75f);
        Set(phantom, "enableKeyboardTestInput", false);
        Set(phantom, "hideVisuals", false);
        b.Grant(OverclockRunBuff.Key);

        phantom.TryActivate(ship);
        Check(ship.IsIntangible && phantom.IsToggleActive && phantom.CurrentCharges == 1, "One charge did not start the phase");
        TickAbility(phantom, 2f);
        phantom.TryActivate(ship);
        Check(phantom.CurrentCharges == 1 && ship.IsIntangible && phantom.ChargeActivationBlockedByEffect,
            "Holding the phase generated a charge or duplicated the effect");
        phantom.TryRelease(ship);
        Check(!ship.IsIntangible && !phantom.IsToggleActive, "Release did not end the charged phase");
        Near(phantom.CooldownRemaining, .75f, "Phase refill duration");
        TickAbility(phantom, .75f);
        Check(phantom.CurrentCharges == 2, "Phase charge was not restored after release");
        phantom.TryActivate(ship);
        var snapshot = JsonUtility.FromJson<WaveCheckpointData>(JsonUtility.ToJson(b.Snapshot()));
        phantom.TryRelease(ship);
        Check(!ship.IsIntangible, "Phase cleanup before restore failed");
        Check(b.f.run.TryRestore(snapshot.infinite, out _) && b.player.RestoreRunState(snapshot.player), "Restore of an active phase failed");
        b.buffs.BindTeam(b.player);
        Check(ship.IsIntangible && phantom.IsToggleActive && phantom.CurrentCharges == 1, "Phase restore duplicated a charge or lost its state");
        TickAbility(phantom, 3.1f);
        Check(!ship.IsIntangible && !phantom.IsToggleActive, "Restored phase did not expire");
        yield return null;
    }
}

using System;
using System.Diagnostics;
using UnityEngine;

public static partial class InfiniteModeRegression
{
    public static void GrazingBuffsStackAndRestore()
    {
        using var preview = new GrazingPreview();
        foreach (bool deathDanceFirst in new[] { false, true })
        {
            using var b = new BuffFixture(withRegeneration: true, createGameObject: preview.Create);
            var first = b.ships[0].gameObject.AddComponent<CircleCollider2D>();
            var second = b.ships[1].gameObject.AddComponent<CircleCollider2D>();
            first.radius = .1f;
            second.radius = .15f;
            Vector3 firstScale = first.transform.localScale, secondScale = second.transform.localScale;
            var outline = b.f.Go("Grazing Buffs Preview Outline");
            outline.transform.SetParent(b.player.transform, false);
            outline.SetActive(true);
            Set(b.player, "grazingOutline", outline.AddComponent<LineRenderer>());
            Call("BeginGrazing", true);
            Near(b.player.GrazingDecayInterval, .7f, "Baseline decay interval");
            Check(b.player.GrazingCapacity == 20, "Baseline cap");
            if (deathDanceFirst) b.Grant(ResonanceRunBuff.Key);
            float perPoint = deathDanceFirst ? .015f : .01f;
            Award(1);
            VerifyPower(perPoint);
            Award(9);
            VerifyPower(10f * perPoint);
            Award(10);
            VerifyPower(20f * perPoint);
            if (deathDanceFirst) b.Grant(DeathDanceRunBuff.Key);
            foreach (int level in new[] { 1, 5, 10 })
            {
                b.Grant(ConcentrationRunBuff.Key, level - b.buffs.GetLevel(ConcentrationRunBuff.Key));
                int expected = (20 + level * 2) * (deathDanceFirst ? 2 : 1);
                Check(b.player.GrazingCapacity == expected && b.player.GrazingCount == 20, "Concentration moved or lost points");
            }
            if (!deathDanceFirst) b.Grant(DeathDanceRunBuff.Key);
            Check(b.player.GrazingCapacity == 80, "Death Dance did not use the effective Concentration limit");

            float baseline = b.player.CaptureRunState().grazingDecayRemaining;
            for (int level = 1; level <= 3; level++)
            {
                b.Grant(EnduranceRunBuff.Key);
                Near(b.player.GrazingDecayInterval, .7f + level * .5f, "Endurance interval");
                Near(b.player.CaptureRunState().grazingDecayRemaining - baseline, level * .5f, "Endurance refreshed instead of extending");
            }

            float padding = b.player.GrazingRadius;
            for (int level = 1; level <= 2; level++)
            {
                b.Grant(PrecisionRunBuff.Key);
                Near(first.radius, .1f * (1f - level * .08f), "First ship hitbox");
                Near(second.radius, .15f * (1f - level * .08f), "Second ship hitbox");
                Check(first.transform.localScale == firstScale && second.transform.localScale == secondScale, "Precision scaled the ship");
                Near(b.player.GrazingRadius, padding, "Precision changed Grazing padding");
                Physics2D.SyncTransforms();
                CheckGrazingContour(first, .1f, padding);
                b.select.SwitchShip();
                CheckGrazingContour(second, .15f, padding);
                b.select.SwitchShip();
            }

            if (!deathDanceFirst) b.Grant(ResonanceRunBuff.Key);
            VerifyPower(.3f);
            Award(80);
            Check(b.player.GrazingCount == 100 && b.player.GrazingEffectivePoints == 90f, "Death Dance overflow");
            VerifyPower(1.35f);

            // A large checkpoint must preserve points above the previous 512-point ceiling.
            Award(600);
            var snapshot = JsonUtility.FromJson<WaveCheckpointData>(JsonUtility.ToJson(b.Snapshot()));
            Check(b.f.checkpoint.Capture(snapshot) && b.f.checkpoint.TryPrepareContinue(), "Overflow checkpoint was rejected");
            float timeScale = Time.timeScale;
            try
            {
                Time.timeScale = 0f;
                for (int i = 0; i < 2; i++)
                {
                    Check(b.player.RestoreRunState(b.f.checkpoint.PendingResume.player), "Overflow restore failed");
                    b.buffs.BindTeam(b.player);
                    Near(b.player.CaptureRunState().grazingDecayRemaining, snapshot.player.grazingDecayRemaining,
                        "Restore changed the decay timer");
                    Check(b.player.GrazingCount == 700 && b.player.GrazingEffectivePoints == 390,
                        "Restored stack was capped or duplicated");
                    VerifyPower(5.85f);
                }
            }
            finally { Time.timeScale = timeScale; }
            foreach (string key in new[] { EnduranceRunBuff.Key, PrecisionRunBuff.Key, ResonanceRunBuff.Key, DeathDanceRunBuff.Key })
            {
                b.buffs.Catalog.TryGet(key, out var definition);
                Check(!b.buffs.CanOffer(definition) && !b.buffs.TryGrant(key, out _), "Capped buff remained eligible");
            }

            var window = Field<object>(b.player, "grazingPoints");
            var clock = window.GetType();
            var tick = (Func<double, float, int, bool>)clock.GetMethod("Tick")
                .CreateDelegate(typeof(Func<double, float, int, bool>), window);
            Award(1);
            double now = Time.timeAsDouble;
            float interval = b.player.GrazingDecayInterval;
            var ship = b.player.CurrentShip;
            ship.SetShieldPoints(2f);
            Set(ship, "damageInvulnerableUntil", -1f);
            Check(ship.TryTakeConfiguredDamage(1f), "Overflow damage was rejected");
            Check(b.player.GrazingCount == 350 && b.player.GrazingEffectivePoints == 215f,
                "Damage did not halve the full count with overflow");
            VerifyPower(3.225f);
            Check(tick(now + interval + .001d, interval, 1), "Overflow did not decay");
            Call("PublishGrazing", true);
            Check(b.player.GrazingCount == 349 && b.player.GrazingEffectivePoints == 214.5f,
                "Decay did not remove one point from overflow");
            VerifyPower(3.2175f);

            var sameRun = b.f.run.Current.Copy();
            sameRun.runBuffs.buffs.Find(p => p.id == ConcentrationRunBuff.Key).level = 100_000;
            Check(b.f.run.TryRestore(sameRun, out _), "Large Concentration level did not validate");
            b.buffs.BindTeam(b.player);
            Check(b.player.GrazingCapacity == 400_040, "Large Concentration level changed Death Dance formula");

            tick(now + 351d * interval, interval, 1);
            Call("PublishGrazing", true);
            VerifyPower(0f);
            Call("EndGrazing");
            Near(first.radius, .1f, "First hitbox did not reset");
            Near(second.radius, .15f, "Second hitbox did not reset");

            object Call(string method, params object[] args)
                => typeof(PlayerController).GetMethod(method, Fields).Invoke(b.player, args);

            void Award(int count)
            {
                for (int i = 0; i < count; i++)
                    Check((bool)Call("TryAwardGrazing", b.player.CurrentShip), "Grazing award rejected");
            }

            void VerifyPower(float bonus)
            {
                foreach (var ship in b.ships)
                {
                    Near(ship.GetComponent<WeaponController>().BeamVisualTransitionRate, 1f + bonus, "Weapon fire rate");
                    Near((float)typeof(ParentShip).GetProperty("RunWeaponDamageMultiplier", Fields).GetValue(ship), 1f, "Grazing modified weapon damage");
                    Near(ship.RunAbilityCooldownMultiplier, 1f / (1f + bonus), "Ability recovery");
                    Near(ship.RunShieldRegenerationMultiplier, 1f + bonus, "Shield recovery");
                    Near(ship.RunHullRegenerationMultiplier, 1f + bonus, "Hull recovery");
                }
            }

            void CheckGrazingContour(CircleCollider2D hitbox, float original, float expectedPadding)
            {
                Call("LateUpdate");
                var line = b.player.GetComponentInChildren<LineRenderer>(true);
                Check(line != null && line.enabled, "Missing outline");
                Near(Vector2.Distance(line.GetPosition(0), hitbox.bounds.center), original + expectedPadding, "Outline shrank");
                var geometry = typeof(PlayerController).Assembly.GetType("GrazingGeometry", true);
                var target = geometry.GetMethod("Target", Fields).Invoke(null, new object[] { hitbox });
                var setup = new[] { target, (object)b.player.CurrentShip };
                Call("ConfigureGrazingTarget", setup);
                var shape = new[] { setup[0] };
                geometry.GetMethod("UseOriginalShape", Fields).Invoke(null, shape);
                Near(((EnemyProjectileCollisionTarget)shape[0]).Radius, original, "Detection geometry shrank");
            }
        }
    }

    public static System.Collections.IEnumerator GrazingBuffsPickupContact()
    {
        using var b = new BuffFixture();
        var ship = b.player.CurrentShip;
        ship.transform.position = new Vector3(200f, 200f, 0f);
        var hull = ship.gameObject.AddComponent<CircleCollider2D>();
        hull.radius = 1f;
        hull.isTrigger = true;
        ship.gameObject.layer = LayerMask.NameToLayer("Player");
        var magnet = ship.gameObject.AddComponent<Magnite>();
        float magnetRadius = magnet.MagnetRadius;
        typeof(PlayerController).GetMethod("BeginGrazing", Fields).Invoke(b.player, new object[] { true });
        b.Grant(PrecisionRunBuff.Key, 2);
        Near(magnet.MagnetRadius, magnetRadius, "Precision changed the magnet radius");

        var go = b.f.Go("Precision direct-contact pickup");
        go.transform.position = ship.transform.position + Vector3.right * .96f;
        go.layer = LayerMask.NameToLayer("Buff");
        var collider = go.AddComponent<CircleCollider2D>();
        collider.radius = .02f;
        collider.isTrigger = true;
        var pickup = go.AddComponent<MetalPickup>();
        Set(pickup, "resourceWallet", b.f.wallet);
        go.SetActive(true);
        Physics2D.SyncTransforms();
        Check(!hull.bounds.Intersects(collider.bounds), "Test pickup already touches the reduced damage hitbox");
        typeof(PlayerController).GetMethod("CollectWithinOriginalHitbox", Fields).Invoke(b.player, null);
        Check(pickup.IsCollected && b.f.wallet.Metal == 1, "Precision changed contact pickup reach");
        yield return null;
    }

    public static void GrazingBuffsDecayAndDensity()
    {
        var type = typeof(PlayerController).Assembly.GetType("GrazingPointWindow", true);
        var window = Activator.CreateInstance(type, nonPublic: true);
        var add = (Action<double, float, int, int>)type.GetMethod("Add")
            .CreateDelegate(typeof(Action<double, float, int, int>), window);
        var tick = (Func<double, float, int, bool>)type.GetMethod("Tick")
            .CreateDelegate(typeof(Func<double, float, int, bool>), window);
        var change = (Action<double>)type.GetMethod("ChangeInterval").CreateDelegate(typeof(Action<double>), window);
        int Count() => (int)type.GetProperty("Count").GetValue(window);
        add(0d, .7f, 1, int.MaxValue);
        for (int level = 1; level <= 3; level++)
        {
            float interval = .7f + .5f * level;
            change(.5d);
            Check(!tick(interval - .01d, interval, 1), "Endurance did not postpone decay");
        }
        Check(tick(2.21d, 2.2f, 1) && Count() == 0, "Endurance III did not decay");

        const int count = 100_000;
        var timer = Stopwatch.StartNew();
        for (int i = 0; i < count; i++) add(10d + i * .00001d, .7f, 1, int.MaxValue);
        Check(Count() == count, "Overflow storage hit a fixed cap");
        tick(12d, .7f, 1);
        Check(Count() == count - 1, "Dense overflow did not decay by one");
        tick(12d + count * .7d, .7f, 1);
        Check(Count() == 0, "Dense overflow could not catch up");
        UnityEngine.Debug.Log($"Grazing points: {count:N0} awards and catch-up decay in {timer.Elapsed.TotalMilliseconds:0.##} ms.");
    }
}

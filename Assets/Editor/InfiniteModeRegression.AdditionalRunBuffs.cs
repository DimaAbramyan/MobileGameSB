using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public static partial class InfiniteModeRegression
{
    static readonly string[] AddedBuffIds = { "kinetic-damage", "plasma-damage", "hull-regeneration",
        "shield-regeneration", "metal-bonus", "pickup-radius", "hull-upgrade" };

    public static void AdditionalBuffIndividualStacks()
    {
        foreach (var id in AddedBuffIds)
        {
            using var b = new BuffFixture();
            float health = b.ships.Sum(s => s.CurrentHealthPoints), maximum = b.ships.Sum(s => s.MaximumHealthPoints);
            b.Grant(id);
            Check(b.buffs.GetLevel(id) == 1 && b.buffs.GetActiveBuffs().Count == 1, "Individual buff API failed: " + id);
            if (id == "kinetic-damage") Near(b.buffs.GetOutgoingDamageMultiplier(EnemyDamageType.Kinetick), 1.05f, id);
            if (id == "plasma-damage") Near(b.buffs.GetOutgoingDamageMultiplier(EnemyDamageType.Plazma), 1.05f, id);
            if (id == "hull-regeneration") Near(b.buffs.HullRegenerationMultiplier, 1.25f, id);
            if (id == "shield-regeneration") Near(b.buffs.ShieldRegenerationMultiplier, 1.15f, id);
            if (id == "pickup-radius") Near(b.buffs.PickupRadiusMultiplier, 1.08f, id);
            if (id == "hull-upgrade")
            {
                Near(b.ships.Sum(s => s.CurrentHealthPoints), health, "Hull upgrade restored current HP");
                Near(b.ships.Sum(s => s.MaximumHealthPoints), maximum + 1f, "Hull maximum HP");
            }
            b.Grant(id);
            if (id == "kinetic-damage") Near(b.buffs.GetOutgoingDamageMultiplier(EnemyDamageType.Kinetick), 1.10f, id);
            if (id == "plasma-damage") Near(b.buffs.GetOutgoingDamageMultiplier(EnemyDamageType.Plazma), 1.10f, id);
            if (id == "hull-regeneration")
            {
                Near(b.buffs.HullRegenerationMultiplier, 1.5625f, id); b.Grant(id, 3);
                Near(b.buffs.HullRegenerationMultiplier, 3f, "Hull regeneration cap");
                Check(b.buffs.GetLevel(id) == 5 && !b.buffs.TryGrant(id, out _), "Hull cap allowed additional grants");
            }
            if (id == "shield-regeneration") Near(b.buffs.ShieldRegenerationMultiplier, 1.3225f, id);
            if (id == "pickup-radius") Near(b.buffs.PickupRadiusMultiplier, 1.16f, id);
            if (id == "metal-bonus")
            {
                Check(b.buffs.TryCollectMetalPickup(b.f.wallet, 100, out _), "Metal collection failed");
                Check(b.f.wallet.Metal == 121, "Metal multiplier is not exactly 1.1^2");
            }
            if (id == "hull-upgrade") Near(b.ships.Sum(s => s.MaximumHealthPoints), maximum + 2f, "Hull stacking");
        }
    }

    static Enemy BuffDamageTarget(BuffFixture b, bool shield)
    {
        var go = b.f.Go("Run Buff typed damage target");
        var enemy = go.AddComponent<Enemy>(); Set(enemy, "DoHaveBuff", false);
        Set(enemy, "_maxHealth", 1000f); enemy._currentHealth = 1000f;
        if (shield)
        {
            var protection = go.AddComponent<EnemyShieldModifier>();
            Set(protection, "showShieldVisual", false); Set(protection, "enemy", enemy);
            Set(protection, "currentShieldPoints", 100f); Set(enemy, "shieldPoints", 100f); Set(enemy, "shieldModifier", protection);
        }
        return enemy;
    }

    public static void AdditionalBuffTypedDamage()
    {
        using var b = new BuffFixture(); var damage = new DealDamageManager();
        var projectile = b.f.Go("Projectile emitted before buffs").AddComponent<Projectile>();
        projectile.Owner = b.ships[0]; projectile.SetDamage(10f);
        // Existing projectiles, direct ability hits and shield profiles read the current modifier at impact.
        b.Grant("kinetic-damage", 2); b.Grant("plasma-damage", 2);
        foreach (var owner in b.ships)
        foreach (var type in new[] { EnemyDamageType.Kinetick, EnemyDamageType.Plazma, EnemyDamageType.Chemical, EnemyDamageType.Default })
        {
            float factor = type == EnemyDamageType.Kinetick || type == EnemyDamageType.Plazma ? 1.10f : 1f;
            var profile = EnemyDamageProfiles.Get(type);
            var target = BuffDamageTarget(b, false);
            var result = damage.DealDamage(target, owner, 10f, type);
            Near(result.HullDamage, 10f * factor * profile.HullMultiplier, "Typed hull damage: " + type);
            var shielded = BuffDamageTarget(b, true);
            var hit = damage.DealDamage(shielded, owner, 10f, type);
            Near(hit.ShieldDamage, type == EnemyDamageType.Chemical ? 0f : 10f * factor * profile.ShieldMultiplier, "Typed shield damage: " + type);
        }
        typeof(Projectile).GetProperty("DamageType").SetValue(projectile, EnemyDamageType.Kinetick);
        Near(damage.DealDamage(BuffDamageTarget(b, false), projectile).HullDamage, 10f * 1.10f * 1.35f, "Legacy projectile missed live buff");
        var passive = b.ships[0].gameObject.AddComponent<DictatorDamagePassiveAbility>();
        passive.Init(b.ships[0]); passive.On(); Set(b.ships[0], "passiveAbility", passive);
        Near(damage.DealDamage(BuffDamageTarget(b, false), b.ships[0], 10f, EnemyDamageType.Kinetick).HullDamage,
            10f * 1.10f * 1.15f * 1.35f, "Run buff did not compose with hull passive");
        b.ships[0].SetShieldPoints(2f); b.ships[0].TryTakeDamage(999f);
        Near(b.ships[0].CurrentShieldPoints, 1f, "Outgoing buffs changed the one-unit incoming damage rule");
        b.select.SwitchShip(); Near(b.player.CurrentShip.GetRunOutgoingDamageMultiplier(EnemyDamageType.Plazma), 1.10f, "Switch lost damage buff");
        LevelLoader.SelectLevel(b.f.config.environment);
        Near(b.ships[1].GetRunOutgoingDamageMultiplier(EnemyDamageType.Kinetick), 1f, "Classic inherited typed damage");
    }

    public static void AdditionalBuffMetalFractionsAndCheckpoint()
    {
        using var b = new BuffFixture(); b.Grant("metal-bonus");
        // Use the actual collectible entry point; direct wallet rewards must stay unchanged.
        void Collect(int count)
        {
            for (int i = 0; i < count; i++)
            {
                var pickup = b.f.Go("Fractional metal pickup").AddComponent<MetalPickup>();
                Set(pickup, "resourceWallet", b.f.wallet); Set(pickup, "runBuffs", b.buffs);
                Check((bool)typeof(MetalPickup).GetMethod("TryApplyCollection", Fields).Invoke(pickup, new object[] { b.ships[i % 2] }),
                    "Actual MetalPickup rejected collection");
            }
        }
        b.f.checkpoint.BeginBattle(); Check(b.f.checkpoint.Capture(b.Snapshot()), "Initial economy checkpoint");
        Collect(7); Check(b.f.wallet.Metal == 7, "Fraction was rounded up per pickup");
        Check(b.f.run.Current.runBuffs.TryGetMetalRemainder(out decimal remainder) && remainder == .7m, "Fractional bonus lost");
        Check(b.f.checkpoint.Capture(b.Snapshot()), "Fraction checkpoint");
        Collect(3); Check(b.f.wallet.Metal == 11, "Ten one-metal pickups must award eleven");
        Check(b.f.checkpoint.TryPrepareContinue(), "Economy checkpoint restore failed");
        Check(b.f.wallet.Metal == 7, "Interrupted-wave metal was not rolled back");
        var saved = b.f.checkpoint.PendingResume;
        Check(b.player.RestoreRunState(saved.player), "Economy player restore failed"); b.buffs.BindTeam(b.player);
        b.f.checkpoint.BeginBattle(); Collect(3);
        Check(b.f.wallet.Metal == 11, "Restored fractional bonus paid twice or disappeared");
        b.f.wallet.Add(ResourceKind.Metal, 10); Check(b.f.wallet.Metal == 21, "Direct reward received pickup multiplier");
        b.Grant("metal-bonus"); Collect(100); Check(b.f.wallet.Metal == 142, "Repeated metal buff fractional accumulation");
        LevelLoader.SelectLevel(b.f.config.environment); Collect(10);
        Check(b.f.wallet.Metal == 152, "Classic pickups inherited metal bonus");
    }

    public static void AdditionalBuffHullAllocationAndLegacy()
    {
        using var b = new BuffFixture(); var initialRun = b.f.run.Current.Copy(); var initialPlayer = b.player.CaptureRunState();
        var global = UnityEngine.Random.state;
        for (int i = 0; i < 5; i++)
        {
            float first = b.ships[0].MaximumHealthPoints, second = b.ships[1].MaximumHealthPoints;
            b.Grant("hull-upgrade"); b.Grant("shield-upgrade");
            float a = b.ships[0].MaximumHealthPoints - first, c = b.ships[1].MaximumHealthPoints - second;
            Check(a + c == 1f && (a == 0f || c == 0f), "Hull upgrade must affect exactly one slot");
        }
        string sequence = JsonUtility.ToJson(b.f.run.Current.runBuffs);
        Check(JsonUtility.ToJson(global) == JsonUtility.ToJson(UnityEngine.Random.state), "Hull allocation touched global RNG");
        Check(b.f.run.Current.runBuffs.randomDraws == 10, "Hull/shield do not share the deterministic draw cursor");
        Check(b.f.checkpoint.Capture(b.Snapshot()), "Hull allocation checkpoint failed");
        for (int i = 0; i < 2; i++)
        {
            Check(b.f.checkpoint.TryPrepareContinue(), "Hull checkpoint continue");
            Check(b.player.RestoreRunState(b.f.checkpoint.PendingResume.player), "Hull restore"); b.buffs.BindTeam(b.player);
            Near(b.ships.Sum(s => s.MaximumHealthPoints), 25f, "Repeated restore re-granted HP");
            Check(JsonUtility.ToJson(b.f.run.Current.runBuffs) == sequence, "Restore rerolled allocations");
        }
        Check(b.f.run.TryRestore(initialRun, out _) && b.player.RestoreRunState(initialPlayer), "Allocation reset");
        b.buffs.BindTeam(b.player);
        for (int i = 0; i < 5; i++) { b.Grant("hull-upgrade"); b.Grant("shield-upgrade"); }
        Check(JsonUtility.ToJson(b.f.run.Current.runBuffs) == sequence, "Hull RNG sequence is not deterministic");
        b.f.run.Finish(false); Near(b.ships.Sum(s => s.MaximumHealthPoints), 20f, "Final defeat retained bonus HP");
        b.f.Start(); b.buffs.BindTeam(b.player);
        var granted = new Dictionary<string, int>();
        foreach (var definition in b.buffs.GetAvailableBuffs())
        {
            if (!b.buffs.CanOffer(definition)) continue;
            int count = definition is DevilsContractRunBuff or EvasiveReflexRunBuff or OverclockRunBuff
                ? 1 : Math.Min(2, definition.MaximumLevel);
            b.Grant(definition.Id, count);
            granted.Add(definition.Id, count);
        }
        var snapshot = b.Snapshot(); Check(b.f.checkpoint.Capture(snapshot), "All catalog buffs must coexist in a checkpoint");
        b.f.run.Finish(true); Check(b.buffs.GetActiveBuffs().Count == 0, "Abandon retained buffs");
        Check(b.f.run.TryRestore(snapshot.infinite, out _) && b.player.RestoreRunState(snapshot.player), "All-buff restore"); b.buffs.BindTeam(b.player);
        Check(b.buffs.GetActiveBuffs().Count == granted.Count && b.buffs.GetActiveBuffs().All(a =>
            granted.TryGetValue(a.Definition.Id, out int count) && a.Level == count), "Buff levels were lost");
        // Original v1 payload has no hull arrays or decimal remainder; IDs/values must remain valid.
        var legacy = initialRun.Copy(); legacy.runBuffs.buffs.Add(new RunBuffProgress { id = "fire-rate", level = 2, hullBySlot = null });
        legacy.runBuffs.metalBonusRemainder = null;
        Check(b.f.run.TryRestore(legacy, out _) && b.player.RestoreRunState(initialPlayer), "Original four-buff save rejected"); b.buffs.BindTeam(b.player);
        Near(b.buffs.FireRateMultiplier, 1.08f, "Legacy fire rate changed");
        b.Grant("hull-upgrade");
        var bad = b.Snapshot(); bad.player.ships[0].runBuffHullBonus++;
        Check(!b.f.checkpoint.IsValid(bad), "Invalid hull projection accepted");
        var oldCatalog = new RunBuffCatalog();
        Set(oldCatalog, "definitions", new List<RunBuffDefinition> { new AbilityCooldownRunBuff(), new FireRateRunBuff(), new SecondChanceRunBuff(), new ShieldUpgradeRunBuff() });
        Check(oldCatalog.Validate(out _) && oldCatalog.Definitions.Count == 41, "Serialized four-definition catalog did not migrate");
        oldCatalog.UpgradeContent(); Check(oldCatalog.Definitions.Count == 41, "Catalog migration duplicated definitions");
    }

    static void RegenStep(MonoBehaviour component, float elapsed)
    {
        Set(component, "lastDamageTime", Time.time - elapsed);
        component.GetType().GetMethod("Update", Fields).Invoke(component, null);
    }
    public static IEnumerator PlayAdditionalBuffRegenerationAndMagnet()
    {
        using var b = new BuffFixture(true);
        var hidden = b.ships[1]; var active = b.ships[0];
        foreach (var ship in b.ships)
        { ship.GetComponent<HealthRegeneration>().enabled = false; ship.GetComponent<ShieldRegeneration>().enabled = false; ship.SetHealthPoints(1f); ship.SetShieldPoints(0f); }
        b.Grant("hull-regeneration", 5); b.Grant("shield-regeneration", 2);
        var hull = hidden.GetComponent<HealthRegeneration>(); var shield = active.GetComponent<ShieldRegeneration>();
        var manager = b.f.Go("Hull recovery battle context").AddComponent<WaveManager>();
        foreach (var ship in b.ships) Set(ship, "waveManager", manager);
        VerifyHullBlocked("Infinite");
        LevelLoader.SelectLevel(b.f.config.environment);
        VerifyHullBlocked("Classic");
        Set(manager, "battleCompleted", true);
        RegenStep(hull, 0f); // Resume the reserve ship timer outside combat.
        RegenStep(hull, 10f);
        Near(hidden.CurrentHealthPoints, 2f, "Classic reserve hull did not recover outside combat");
        RegenStep(active.GetComponent<HealthRegeneration>(), 10f);
        Near(active.CurrentHealthPoints, 1f, "Classic active hull recovered outside combat");
        hidden.SetHealthPoints(1f);
        LevelLoader.SelectInfinite(b.f.config.environment, 1);
        VerifyHullBlocked("Infinite between battles");
        RegenStep(shield, .29f); Near(active.CurrentShieldPoints, 0f, "Shield buff shortened post-hit delay");
        RegenStep(shield, .301f); Near(active.CurrentShieldPoints, 1f, "Shield recovery must heal one unit");
        RegenStep(shield, .3f / 1.3225f + .001f); Near(active.CurrentShieldPoints, 2f, "Shield buff did not shorten repeat interval");
        Near(active.MaximumShieldPoints, 2f, "Shield regeneration increased maximum");
        var saved = b.Snapshot();
        Check(b.f.checkpoint.Capture(saved) && b.f.checkpoint.TryPrepareContinue(), "Recovery checkpoint restore failed");
        Check(b.player.RestoreRunState(b.f.checkpoint.PendingResume.player), "Recovery ship restore failed"); b.buffs.BindTeam(b.player);
        VerifyHullBlocked("Restored Infinite checkpoint");
        b.select.SwitchShip();
        VerifyHullBlocked("Infinite after switching");
        b.select.SwitchShip();
        var magnet = active.GetComponentInChildren<Magnite>(true);
        magnet.ActivateRadiusMultiplier(2f, 100f); float radius = magnet.MagnetRadius, attraction = magnet.AttractionRadius, speed = magnet.forceAmount;
        b.Grant("pickup-radius", 2);
        Near(magnet.MagnetRadius, radius * 1.16f, "Run/temporary pickup radius did not compose");
        Near(magnet.AttractionRadius, attraction * 1.16f, "Attraction radius ignored buff"); Near(magnet.forceAmount, speed, "Pickup buff changed attraction speed");
        var pickupHost = b.f.Go("Metal inside expanded absorption radius");
        var pickup = pickupHost.AddComponent<MetalPickup>(); pickupHost.AddComponent<CircleCollider2D>().isTrigger = true;
        Set(pickup, "resourceWallet", b.f.wallet); Set(pickup, "runBuffs", b.buffs);
        pickupHost.transform.position = magnet.GetMagnetCenter() + Vector2.right * radius * 1.1f;
        magnet.forceAmount = 0f; pickupHost.SetActive(true); Physics2D.SyncTransforms();
        typeof(Magnite).GetMethod("FixedUpdate", Fields).Invoke(magnet, null);
        Check(pickup.IsCollected && b.f.wallet.Metal == 1, "Expanded magnet did not collect a real MetalPickup");
        Check(!pickup.TryCollect(active), "Collected metal pickup paid twice");
        Near(magnet.GetComponent<CircleCollider2D>().radius, magnet.MagnetRadius, "Collider radius did not refresh live");
        LevelLoader.SelectLevel(b.f.config.environment);
        Near(magnet.MagnetRadius, radius, "Classic retained Run pickup radius");
        Near(b.ships[1].RunHullRegenerationMultiplier, 1f, "Classic retained Run regeneration");
        yield return null;

        void VerifyHullBlocked(string context)
        {
            foreach (var ship in b.ships)
            {
                RegenStep(ship.GetComponent<HealthRegeneration>(), 10f);
                ship.AddMaxHealthPoints(1f);
                Near(ship.CurrentHealthPoints, 1f, context + " restored HP");
                ship.AddMaxHealthPoints(-1f);
            }
        }
    }
}

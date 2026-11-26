using System;
using TMPro;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Localization.Settings;

/// <summary>Scene-local adapter for the shared hazard simulation. Allocated only on opted-in battles.</summary>
public sealed class BattleAnomalyRuntime : IDisposable
{
    private static readonly ProfilerMarker TickMarker = new("BattleAnomalies.Runtime");
    private readonly BattleAnomalyVisuals art;
    private readonly GameObject root;
    private readonly PlayerController player;
    private readonly LightAbsorptionView lightAbsorption;
    private readonly ShipSelect team;
    private readonly EnemyProjectileEcsSpawner projectiles;
    private readonly PlayerProjectileCollisionRegistry registry;
    private readonly SpriteRenderer[] clouds;
    private readonly SpriteRenderer[] portals;
    private readonly BattleMeteorTarget[] meteors;
    private readonly SpriteRenderer[] bursts;
    private readonly float[] burstTime;
    private readonly TMP_Text status;
    private readonly GameObject statusRoot;
    private readonly string switchMessage, shieldMessage, bothMessage;
    private int displayedStatus = -1;
    private bool disposed;
    public BattleAnomalySimulation Simulation { get; }
    public event Action<BattleHazard> MeteorDestroyed;

    public BattleAnomalyRuntime(Transform parent, BattleAnomalyPlan plan, BattleAnomalySnapshot snapshot,
        PlayerController player, EnemyProjectileEcsSpawner projectiles, PlayerProjectileCollisionRegistry registry)
    {
        Simulation = new BattleAnomalySimulation(plan);
        if (snapshot != null) Simulation.Restore(snapshot);
        this.player = player;
        var lightSettings = plan.Find(BattleAnomalyKind.LightAbsorption)?.lightAbsorption;
        if (lightSettings != null) lightAbsorption = new LightAbsorptionView(lightSettings, player);
        team = player.GetComponent<ShipSelect>();
        this.projectiles = projectiles;
        this.registry = registry;
        projectiles?.ConfigureAnomalyRicochet(plan, Simulation);
        var indestructible = Simulation.ProjectileProtection;
        if (indestructible != null)
        {
            projectiles?.ConfigureAnomalyProjectileProtection(true);
            team.SetTeamProjectileDamageMultiplier(indestructible.playerProjectileDamageMultiplier);
        }
        team.AnomalySimulation = Simulation.Nebula != null ? Simulation : null;
        float hull = plan.Find(BattleAnomalyKind.ShieldSuppression)?.hullMultiplier ?? 0f;
        team.SetTeamShieldSuppression(hull);
        if (Simulation.Nebula != null || Simulation.Meteor != null || Simulation.PortalSettings != null)
        {
            art = new BattleAnomalyVisuals();
            root = new GameObject("Battle Anomaly Effects");
            root.transform.SetParent(parent, false);
            if (Simulation.PortalSettings != null)
            {
                portals = new[] { CreateRenderer("Spatial Portal A", -10), CreateRenderer("Spatial Portal B", -10) };
                foreach (var portal in portals) portal.sprite = art.Portal;
                if (player.CurrentShip != null && EnemyEmissionOriginSettings.TryGetGameplayBounds(
                        player.GameplayCamera, player.CurrentShip.transform.position.z, out var bounds))
                    Simulation.PreparePortals(bounds);
                PublishPortals(player.CurrentShip != null ? player.CurrentShip.transform.position.z : 0f);
            }
            clouds = new SpriteRenderer[Simulation.Nebula?.maxActive ?? 0];
            for (int i = 0; i < clouds.Length; i++)
            {
                clouds[i] = CreateRenderer("Nebula", -20);
                clouds[i].sprite = art.Nebula(Simulation.Nebula.shape);
            }
            meteors = new BattleMeteorTarget[Simulation.Meteor?.maxActive ?? 0];
            if (meteors.Length > 0)
            {
                art.Meteor(0);
                art.Meteor(1);
                art.Meteor(2);
                _ = art.Warning;
            }
            for (int i = 0; i < meteors.Length; i++)
            {
                var renderer = CreateRenderer("Meteor", -5);
                var hitbox = renderer.gameObject.AddComponent<CircleCollider2D>();
                hitbox.isTrigger = true;
                hitbox.radius = .5f;
                hitbox.enabled = false;
                // ECS reads the collider snapshot. Physics contacts are limited to legacy player shots.
                renderer.gameObject.layer = LayerMask.NameToLayer("Enemy");
                hitbox.excludeLayers = ~LayerMask.GetMask("PlayerBullets");
                meteors[i] = renderer.gameObject.AddComponent<BattleMeteorTarget>();
                meteors[i].Initialize(this, renderer, hitbox);
                var rim = new GameObject("Collision outline").AddComponent<SpriteRenderer>();
                rim.transform.SetParent(renderer.transform, false);
                rim.sortingOrder = renderer.sortingOrder + 1;
                rim.sprite = art.MeteorOutline;
                meteors[i].Outline = rim;
            }
            bursts = new SpriteRenderer[Mathf.Min(meteors.Length, 8)];
            burstTime = new float[bursts.Length];
            for (int i = 0; i < bursts.Length; i++)
            {
                bursts[i] = CreateRenderer("Meteor fragments", -4);
                bursts[i].sprite = art.Burst;
            }
        }
        if (Simulation.Nebula != null || hull > 0f)
        {
            status = CreateStatus(parent, out statusRoot);
            bool russian = LocalizationSettings.SelectedLocale?.Identifier.Code.StartsWith("ru", StringComparison.Ordinal) == true;
            switchMessage = russian ? "Туманность: смена корабля заблокирована" : "Nebula: ship switching blocked";
            shieldMessage = russian ? "Щиты отключены" : "Shields suppressed";
            bothMessage = shieldMessage + "\n" + switchMessage;
        }
    }

    private SpriteRenderer CreateRenderer(string name, int order)
    {
        var renderer = new GameObject(name).AddComponent<SpriteRenderer>();
        renderer.transform.SetParent(root.transform, false);
        renderer.sortingOrder = order;
        renderer.enabled = false;
        return renderer;
    }

    private static TMP_Text CreateStatus(Transform parent, out GameObject canvasObject)
    {
        canvasObject = new GameObject("Anomaly Status", typeof(RectTransform), typeof(Canvas));
        canvasObject.transform.SetParent(parent, false);
        var canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 2;
        var label = new GameObject("Status", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        label.transform.SetParent(canvas.transform, false);
        label.raycastTarget = false;
        label.alignment = TextAlignmentOptions.Center;
        label.fontSize = 18;
        label.fontStyle = FontStyles.Bold;
        label.color = new Color(1f, .86f, .64f);
        label.rectTransform.anchorMin = new Vector2(.1f, .76f);
        label.rectTransform.anchorMax = new Vector2(.9f, .88f);
        label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
        return label;
    }

    public void Tick(float delta)
    {
        if (disposed) return;
        lightAbsorption?.BindBattleCamera();
        if (player.CurrentShip == null) return;
        using var marker = TickMarker.Auto();
        var ship = player.CurrentShip;
        if (root != null && delta > 0f)
        {
            Vector3 position = ship.transform.position;
            if (EnemyEmissionOriginSettings.TryGetGameplayBounds(player.GameplayCamera, position.z, out var bounds))
            {
                Simulation.Step(delta, bounds, position);
                PublishPortals(position.z);
                UpdateMeteors(bounds, position.z, delta);
                if (disposed) return;
                UpdateClouds(position.z);
            }
        }
        if (status == null || player.CurrentShip == null) return;
        int flags = (player.CurrentShip.ShieldsSuppressed ? 1 : 0) | (team.NebulaBlocksSwitch ? 2 : 0);
        if (flags == displayedStatus) return;
        displayedStatus = flags;
        status.text = flags == 3 ? bothMessage : flags == 2 ? switchMessage : flags == 1 ? shieldMessage : string.Empty;
    }

    private void PublishPortals(float z)
    {
        if (portals == null) return;
        var pair = Simulation.Portals;
        projectiles?.SetSpatialPortals(pair);
        if (registry != null) registry.SpatialPortals = pair;
        portals[0].enabled = portals[1].enabled = pair.IsActive;
        if (!pair.IsActive) return;
        var size = Vector2.one * (pair.Radius * 2f);
        SetPose(portals[0], new Vector2(pair.First.x, pair.First.y), size, z);
        SetPose(portals[1], new Vector2(pair.Second.x, pair.Second.y), size, z);
        Color color = Color.Lerp(Color.cyan, new Color(.83f, .64f, 1f), (pair.Generation & 1) * 1f);
        color.a = Simulation.PortalOpacity;
        portals[0].color = portals[1].color = color;
    }

    private void UpdateClouds(float z)
    {
        for (int i = 0; i < clouds.Length; i++)
        {
            var renderer = clouds[i];
            renderer.enabled = i < Simulation.Nebulae.Count;
            if (!renderer.enabled) continue;
            var hazard = Simulation.Nebulae[i];
            SetPose(renderer, hazard.position, hazard.halfSize * 2f, z);
            renderer.color = hazard.warningLeft > 0f ? new Color(.65f, .83f, 1f, .62f) : Color.white;
        }
    }

    private void UpdateMeteors(Rect bounds, float z, float delta)
    {
        for (int i = 0; i < bursts.Length; i++)
        {
            float remaining = burstTime[i];
            if (remaining <= 0f) continue;
            burstTime[i] = remaining - delta;
            bursts[i].enabled = burstTime[i] > 0f;
            bursts[i].color = new Color(1f, 1f, 1f, Mathf.Clamp01(burstTime[i] * 4f));
        }
        // Stable assignment means moving an item in the simulation list never changes its collision ID.
        foreach (var view in meteors)
            if (view.Id != 0 && !HasMeteor(view.Id)) Release(view);
        for (int i = Simulation.Meteors.Count - 1; i >= 0; i--)
        {
            var hazard = Simulation.Meteors[i];
            var view = FindView(hazard.id);
            if (view == null) continue;
            Vector2 previous = view.Id == hazard.id && view.IsLive ? (Vector2)view.transform.position : hazard.position;
            bool isLive = hazard.warningLeft <= 0f;
            bool warning = !isLive || hazard.position.y - hazard.halfSize.y > bounds.yMax;
            view.Id = hazard.id;
            view.IsLive = !warning;
            view.Renderer.enabled = true;
            view.Renderer.sprite = warning ? art.Warning : art.Meteor(hazard.variant);
            view.Outline.enabled = !warning;
            Vector2 position = warning ? new Vector2(hazard.position.x, bounds.yMax - hazard.halfSize.y - .12f)
                : hazard.position;
            SetPose(view.Renderer, position, hazard.halfSize * 2f, z, warning ? 0f : hazard.angle);
            bool canShoot = !warning && Simulation.Meteor.destructible;
            if (view.Hitbox.enabled != canShoot)
            {
                view.Hitbox.enabled = canShoot;
                if (canShoot) registry?.RegisterDamageReceiver(view);
                else registry?.UnregisterDamageReceiver(view);
            }
            var ship = player.CurrentShip;
            if (warning || ship == null || ship.IsDestroyed || ship.IsIntangible || ship.IsDamageInvulnerable
                || player.ControlsLocked || !HitsShip(hazard, previous, ship)) continue;
            // A defensive ability can absorb or convert the impact. Resolve it once in either case.
            ship.TryTakeConfiguredDamage(Simulation.Meteor.damage);
            if (disposed) return;
            Simulation.RemoveMeteor(hazard.id);
            Release(view);
        }
    }

    private static bool HitsShip(in BattleHazard hazard, Vector2 from, ParentShip ship)
    {
        Collider2D hitbox = ship.DamageHitboxCollider;
        if (hitbox == null || !hitbox.enabled) return false;
        Vector2 center = hitbox.bounds.center;
        Vector2 travel = hazard.position - from;
        float t = travel.sqrMagnitude > 0f ? Mathf.Clamp01(Vector2.Dot(center - from, travel) / travel.sqrMagnitude) : 0f;
        Vector2 closest = from + travel * t;
        return (hitbox.ClosestPoint(closest) - closest).sqrMagnitude <= hazard.halfSize.x * hazard.halfSize.x;
    }

    private bool HasMeteor(int id)
    {
        for (int i = 0; i < Simulation.Meteors.Count; i++)
            if (Simulation.Meteors[i].id == id) return true;
        return false;
    }

    private BattleMeteorTarget FindView(int id)
    {
        BattleMeteorTarget free = null;
        foreach (var view in meteors)
        {
            if (view.Id == id) return view;
            if (view.Id == 0 && free == null) free = view;
        }
        return free;
    }

    internal void Damage(BattleMeteorTarget view, float damage)
    {
        if (disposed || !Simulation.DamageMeteor(view.Id, damage, out var hazard)) return;
        float z = view.transform.position.z;
        Release(view);
        for (int i = 0; i < bursts.Length; i++)
        {
            if (burstTime[i] > 0f) continue;
            SetPose(bursts[i], hazard.position, hazard.halfSize * 3.2f, z, hazard.angle);
            bursts[i].color = Color.white;
            bursts[i].enabled = true;
            burstTime[i] = .28f;
            break;
        }
        MeteorDestroyed?.Invoke(hazard);
    }

    private void Release(BattleMeteorTarget view)
    {
        registry?.UnregisterDamageReceiver(view);
        view.Id = 0;
        view.IsLive = false;
        view.Hitbox.enabled = view.Renderer.enabled = view.Outline.enabled = false;
    }

    private static void SetPose(SpriteRenderer renderer, Vector2 position, Vector2 size, float z, float angle = 0f)
    {
        var transform = renderer.transform;
        transform.SetPositionAndRotation(new Vector3(position.x, position.y, z), Quaternion.Euler(0f, 0f, angle));
        transform.localScale = new Vector3(size.x, size.y, 1f);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        lightAbsorption?.Dispose();
        projectiles?.ConfigureAnomalyRicochet(null, null);
        projectiles?.ConfigureAnomalyProjectileProtection(false);
        if (portals != null)
        {
            projectiles?.SetSpatialPortals(default);
            if (registry != null) registry.SpatialPortals = default;
        }
        if (team != null)
        {
            team.AnomalySimulation = null;
            team.SetTeamShieldSuppression(0f);
            team.SetTeamProjectileDamageMultiplier(1f);
        }
        if (meteors != null)
            foreach (var meteor in meteors) if (meteor != null) Release(meteor);
        MeteorDestroyed = null;
        BattleAnomalyVisuals.Destroy(root);
        BattleAnomalyVisuals.Destroy(statusRoot);
        art?.Dispose();
    }
}

using TMPro;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;
using Zenject;

public partial class PlayerController
{
    [Header("Grazing")]
    [SerializeField, Range(1, 512)] private int grazingMaxPoints = 20;
    [SerializeField, Min(.01f)] private float grazingDecayInterval = .7f;
    [SerializeField, Min(1)] private int grazingPointsPerDecay = 1;
    [SerializeField, Range(0f, 1f)] private float grazingDamageLossFraction = .5f;
    [Tooltip("World-space distance outwards from the active ship's damage hitbox.")]
    [Min(0f)] public float GrazingRadius = 1f;
    [FormerlySerializedAs("grazingWeaponDamagePerPoint")]
    [SerializeField, Min(0f)] private float grazingWeaponFireRatePerPoint = .01f;
    [SerializeField, Min(0f)] private float grazingAbilityRecoveryPerPoint = .01f;
    [SerializeField, Min(0f)] private float grazingShieldRecoveryPerPoint = .01f;
    [SerializeField, Min(0f)] private float grazingHullRecoveryPerPoint = .01f;
    [SerializeField] private bool showGrazingOutline = true;
    [SerializeField] private Color grazingOutlineColor = new(.37f, .92f, 1f, .42f);
    [SerializeField, Min(.001f)] private float grazingOutlineWidth = .012f;
    [SerializeField] private Material grazingOutlineMaterial;
    [SerializeField] private TMP_Text grazingCountText;

    [InjectOptional] private GameSettings grazingGameSettings;
    private readonly GrazingPointWindow grazingPoints = new();
    private Text legacyGrazingCountText;
    private int displayedGrazingCount = -1;
    private int displayedGrazingLimit;
    private float appliedGrazingDecayInterval;
    private float precisionScale = 1f;
    private RunBuffModifiers grazingBuffs = RunBuffModifiers.Identity;
    private readonly System.Collections.Generic.List<Collider2D> grazingPickupHits = new();
    private LineRenderer grazingOutline;
    private Material runtimeGrazingMaterial;
    private bool grazingActive;
    private float grazingCooldownFactor = 1f;

    public int GrazingCount => grazingPoints.Count;
    internal bool GrazingActive => grazingActive;
    public int GrazingCapacity => grazingBuffs.GetGrazingCapacity(Mathf.Clamp(grazingMaxPoints, 1, 512));
    public float GrazingEffectivePoints
    {
        get
        {
            int full = Mathf.Min(GrazingCount, GrazingCapacity);
            return full + (GrazingCount - full) * grazingBuffs.GrazingOverflowEfficiency;
        }
    }
    private int GrazingStorageCapacity => grazingBuffs.GrazingOverflow ? int.MaxValue : GrazingCapacity;
    public float GrazingDecayInterval => Mathf.Max(.01f, grazingDecayInterval) + grazingBuffs.GrazingDecayIntervalBonus;
    private int GrazingPointsPerDecay => Mathf.Max(1, grazingPointsPerDecay);
    internal float GrazingWeaponFireRate { get; private set; } = 1f;
    internal float GrazingCooldownFactor => grazingCooldownFactor;
    internal float GrazingShieldRecovery => GrazingMultiplier(grazingShieldRecoveryPerPoint);
    internal float GrazingHullRecovery => GrazingMultiplier(grazingHullRecoveryPerPoint);
    private float GrazingMultiplier(float perPoint) => 1f + GrazingEffectivePoints
        * (grazingBuffs.GrazingBonusPerPoint > 0f ? grazingBuffs.GrazingBonusPerPoint : Mathf.Max(0f, perPoint));

    internal void RefreshGrazingBuffs(bool adjustRecovery = true)
    {
        double now = Time.timeAsDouble;
        if (appliedGrazingDecayInterval > 0f)
            grazingPoints.Tick(now, appliedGrazingDecayInterval, GrazingPointsPerDecay);
        grazingBuffs = grazingActive && CurrentShip != null ? CurrentShip.WeaponRunModifiers : RunBuffModifiers.Identity;
        float interval = GrazingDecayInterval;
        if (appliedGrazingDecayInterval > 0f && interval != appliedGrazingDecayInterval)
            grazingPoints.ChangeInterval((double)interval - appliedGrazingDecayInterval);
        appliedGrazingDecayInterval = interval;
        if (precisionScale != grazingBuffs.GrazingHitboxScale)
        {
            precisionScale = grazingBuffs.GrazingHitboxScale;
            shipSelect?.ApplyGrazingHitboxScale(precisionScale);
        }
        grazingPoints.Limit(GrazingStorageCapacity);
        grazingPoints.Tick(now, interval, GrazingPointsPerDecay);
        PublishGrazing(adjustRecovery);
    }

    private void CollectWithinOriginalHitbox()
    {
        if (precisionScale == 1f || CurrentShip == null || CurrentShip.IsDestroyed) return;
        CurrentShip.CollectWithinOriginalHitbox(grazingPickupHits);
    }

    internal void BeginGrazing(bool enabled)
    {
        EndGrazing();
        grazingActive = enabled;
        BindGrazingCount(enabled);
        if (grazingCountText != null) grazingCountText.enabled = enabled;
        if (legacyGrazingCountText != null) legacyGrazingCountText.enabled = enabled;
        displayedGrazingCount = -1;
        RefreshGrazingBuffs();
    }

    internal void EndGrazing()
    {
        grazingActive = false;
        grazingPoints.Clear();
        RefreshGrazingBuffs();
        if (grazingOutline != null) grazingOutline.enabled = false;
    }

    internal bool TryAwardGrazing(ParentShip ship)
    {
        if (!CanGraze(ship) || GrazingRadius <= 0f) return false;
        if (grazingPoints.Add(Time.timeAsDouble, GrazingDecayInterval, GrazingPointsPerDecay, GrazingStorageCapacity))
            ship.CreditRunBuffGrazingCharge();
        PublishGrazing();
        return true;
    }

    internal void ApplyGrazingDamageLoss()
    {
        if (!grazingActive || GrazingCount == 0) return;
        grazingPoints.Tick(Time.timeAsDouble, GrazingDecayInterval, GrazingPointsPerDecay);
        grazingPoints.LoseFraction(Mathf.Clamp01(grazingDamageLossFraction));
        PublishGrazing();
    }

    private bool CanGraze(ParentShip ship) => grazingActive && Time.timeScale > 0f && ship != null
        && ship == CurrentShip && !ship.IsDestroyed && !ship.IsIntangible && !ship.IsDamageInvulnerable
        && grazingGameSettings?.IsGodModeOn != true;

    internal void ConfigureGrazingTarget(ref EnemyProjectileCollisionTarget target, ParentShip ship)
    {
        if (!grazingActive || !float.IsFinite(GrazingRadius) || GrazingRadius <= 0f) return;
        target.GrazingPadding = GrazingRadius;
        target.GrazingShapeScale = ship.GrazingShapeScale;
        target.GrazingEligible = CanGraze(ship) ? (byte)1 : (byte)0;
    }

    private void PublishGrazing(bool adjustRecovery = true)
    {
        GrazingWeaponFireRate = GrazingMultiplier(grazingWeaponFireRatePerPoint);
        float previous = grazingCooldownFactor;
        grazingCooldownFactor = 1f / GrazingMultiplier(grazingAbilityRecoveryPerPoint);
        if (adjustRecovery && previous != grazingCooldownFactor)
            shipSelect?.ApplyRunBuffRecoveryChange(previous, grazingCooldownFactor);

        int limit = grazingBuffs.GrazingCapacityBonus > 0 || grazingBuffs.GrazingOverflow ? GrazingCapacity : 0;
        if (displayedGrazingCount == GrazingCount && displayedGrazingLimit == limit) return;
        displayedGrazingCount = GrazingCount;
        displayedGrazingLimit = limit;
        if (grazingCountText != null)
        {
            if (limit > 0) grazingCountText.SetText("{0} / {1}", GrazingCount, limit);
            else grazingCountText.SetText("{0}", GrazingCount);
        }
        if (legacyGrazingCountText != null)
            legacyGrazingCountText.text = limit > 0 ? $"{GrazingCount} / {limit}" : GrazingCount.ToString();
    }

    private void LateUpdate()
    {
        if (grazingActive && grazingPoints.Tick(Time.timeAsDouble, GrazingDecayInterval, GrazingPointsPerDecay))
            PublishGrazing();
        UpdateGrazingOutline();
    }

    private void BindGrazingCount(bool createIfMissing)
    {
        if (grazingCountText != null || legacyGrazingCountText != null) return;
        Transform hud = null;
        Transform namedCount = null;
        foreach (var root in gameObject.scene.GetRootGameObjects())
        foreach (var child in root.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == "GrazingCount") namedCount = child;
            if (child.name == "MainHUD") hud = child;
        }
        if (namedCount != null)
        {
            grazingCountText = namedCount.GetComponentInChildren<TMP_Text>(true);
            if (grazingCountText == null) legacyGrazingCountText = namedCount.GetComponentInChildren<Text>(true);
            return;
        }
        if (!createIfMissing || hud == null) return;
        var label = new GameObject("GrazingCount", typeof(RectTransform));
        label.transform.SetParent(hud, false);
        var rect = (RectTransform)label.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(.5f, 1f);
        rect.anchoredPosition = new Vector2(0f, -58f);
        rect.sizeDelta = new Vector2(88f, 30f);
        grazingCountText = label.AddComponent<TextMeshProUGUI>();
        grazingCountText.alignment = TextAlignmentOptions.Center;
        grazingCountText.fontSize = 22f;
        grazingCountText.color = new Color(.66f, .96f, 1f);
        grazingCountText.raycastTarget = false;
    }

    private const int GrazingSegments = 64;
    private const int GrazingArcSegments = GrazingSegments / 4;
    private static readonly Vector2[] GrazingDirections = CreateGrazingDirections();
    private readonly Vector3[] grazingCirclePoints = new Vector3[GrazingSegments];
    private readonly Vector3[] grazingBoxPoints = new Vector3[GrazingSegments + 4];

    private static Vector2[] CreateGrazingDirections()
    {
        var directions = new Vector2[GrazingSegments];
        for (int i = 0; i < directions.Length; i++)
        {
            float angle = i * (2f * Mathf.PI / directions.Length);
            directions[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        }
        return directions;
    }

    private void UpdateGrazingOutline()
    {
        var hitbox = grazingActive && showGrazingOutline && GrazingRadius > 0f && float.IsFinite(GrazingRadius)
            && CurrentShip != null && !CurrentShip.IsDestroyed ? CurrentShip.DamageHitboxCollider : null;
        if (hitbox == null || !hitbox.isActiveAndEnabled)
        {
            if (grazingOutline != null) grazingOutline.enabled = false;
            return;
        }

        if (grazingOutline == null)
        {
            var go = new GameObject("Grazing Outline", typeof(LineRenderer));
            go.transform.SetParent(transform, false);
            grazingOutline = go.GetComponent<LineRenderer>();
            grazingOutline.useWorldSpace = true;
            grazingOutline.loop = true;
            grazingOutline.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            grazingOutline.receiveShadows = false;
            grazingOutline.sortingOrder = -1;
            if (grazingOutlineMaterial != null) grazingOutline.sharedMaterial = grazingOutlineMaterial;
            else
            {
                var shader = Shader.Find("Sprites/Default");
                if (shader != null) grazingOutline.sharedMaterial = runtimeGrazingMaterial = new Material(shader);
            }
        }

        var shape = GrazingGeometry.Target(hitbox);
        shape.GrazingShapeScale = CurrentShip.GrazingShapeScale;
        GrazingGeometry.UseOriginalShape(ref shape);
        var center = new Vector3(shape.Center.x, shape.Center.y, hitbox.bounds.center.z);
        float radius = GrazingRadius + shape.Radius;
        bool circle = shape.IsCircle != 0;
        Vector3[] points = circle ? grazingCirclePoints : grazingBoxPoints;
        if (circle)
        {
            for (int i = 0; i < points.Length; i++)
                points[i] = center + (Vector3)(GrazingDirections[i] * radius);
        }
        else
        {
            var right = new Vector2(shape.BoxRight.x, shape.BoxRight.y);
            var up = new Vector2(-right.y, right.x);
            for (int i = 0; i < points.Length; i++)
            {
                int quadrant = i / (GrazingArcSegments + 1);
                Vector2 offset = GrazingDirections[(i - quadrant) % GrazingSegments] * radius;
                offset.x += quadrant is 0 or 3 ? shape.BoxHalfSize.x : -shape.BoxHalfSize.x;
                offset.y += quadrant < 2 ? shape.BoxHalfSize.y : -shape.BoxHalfSize.y;
                points[i] = center + (Vector3)(right * offset.x + up * offset.y);
            }
        }
        grazingOutline.positionCount = points.Length;
        grazingOutline.SetPositions(points);
        grazingOutline.startColor = grazingOutline.endColor = grazingOutlineColor;
        grazingOutline.widthMultiplier = Mathf.Max(.001f, grazingOutlineWidth);
        grazingOutline.enabled = true;
    }

    private void OnDestroy()
    {
        if (runtimeGrazingMaterial != null) Destroy(runtimeGrazingMaterial);
    }
}

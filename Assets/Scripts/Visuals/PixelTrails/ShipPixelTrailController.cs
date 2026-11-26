using System;
using UnityEngine;
using Zenject;

[Serializable]
public sealed class ShipPixelTrailMount
{
    public string engineId;
    public Transform point;
    [Min(0)] public float intensityMultiplier = 1f;
    [Tooltip("Overrides profile direction with a direction in this point's local space.")]
    public bool overrideDirection;
    public Vector2 emissionDirection = Vector2.down;
    public string DisplayName => string.IsNullOrEmpty(engineId) ? (point != null ? point.name : "Engine") : engineId;
    public PixelTrailProfile profile;
    public bool emissionEnabled = true;
    public int seedOffset;
    public bool speedAffectsEmission;
    [Min(.001f)] public float referenceSpeed = 5f;
    [Range(.01f, 1f)] public float minimumEmissionMultiplier = .1f;
    public AnimationCurve emissionOverSpeed = AnimationCurve.Linear(0, 1, 1, 1.8f);
}

/// <summary>Authoring points remain on the ship; particle systems belong to the player's host.</summary>
[DisallowMultipleComponent, RequireComponent(typeof(ParentShip))]
public sealed class ShipPixelTrailController : MonoBehaviour
{
    [SerializeField] private ParentShip owner;
    [SerializeField, Tooltip("Optional explicit host for standalone ships. Team ships resolve through their injected/parent PlayerController.")]
    private PixelTrailHost host;
    [SerializeField] private ShipPixelTrailMount[] mounts = Array.Empty<ShipPixelTrailMount>();
    [SerializeField] private ShipPixelTrailGlobalSettings globalTrailSettings = new();
    public ShipPixelTrailGlobalSettings GlobalTrailSettings => globalTrailSettings ??= new ShipPixelTrailGlobalSettings();
    private PixelTrailModifiers boundModifiers = PixelTrailModifiers.Identity;
    [InjectOptional] private PlayerController player;
    private PixelTrailEmitter[] emitters;
    private Color32?[] chosenColors;
    private bool selected;
    private bool hasCustomization;
    private PixelTrailProfile customProfile;
    private Color32 customColor;
    public ParentShip Owner => owner;
    public PixelTrailHost Host => host;
    public ShipPixelTrailMount[] Mounts => mounts;
    public bool IsInitialized => emitters != null;

    private void Awake() { if (owner == null) TryGetComponent(out owner); }
    private void OnEnable() => Initialize();

    private PixelTrailProfile ProfileFor(int index) => hasCustomization ? customProfile : mounts[index].profile;
    private bool CanEmit(int index) => mounts[index] != null && mounts[index].emissionEnabled
        && ProfileFor(index) != null;

    public void Initialize()
    {
        if (owner == null) TryGetComponent(out owner);
        if (host == null)
        {
            if (player == null) player = GetComponentInParent<PlayerController>();
            if (player == null)
            {
                Debug.LogError("Ship trail needs a PlayerController parent/injection or an explicit host.", this);
                return;
            }
            host = player.GetComponent<PixelTrailHost>();
            if (host == null) host = player.gameObject.AddComponent<PixelTrailHost>();
        }
        if (emitters == null)
        {
            emitters = new PixelTrailEmitter[mounts.Length];
            chosenColors = new Color32?[mounts.Length];
            for (int i = 0; i < mounts.Length; i++)
            {
                var mount = mounts[i];
                if (mount == null || mount.point == null || !mount.point.IsChildOf(transform))
                {
                    Debug.LogError("Ship trail mount needs a child point.", this);
                    continue;
                }
                bool duplicate = false;
                for (int j = 0; j < i; j++)
                    if (mounts[j] != null && mounts[j].point == mount.point) duplicate = true;
                if (duplicate)
                {
                    Debug.LogError("Ship trail points must be unique.", this);
                    continue;
                }
                if (!hasCustomization && mount.profile == null)
                {
                    Debug.LogError("Ship trail mount needs a profile.", this);
                    continue;
                }
                var emitter = mount.point.GetComponent<PixelTrailEmitter>();
                if (emitter == null) emitter = mount.point.gameObject.AddComponent<PixelTrailEmitter>();
                emitter.enabled = false;
                emitter.clearOnStop = false;
                emitter.sustainWhileStationary = true;
                emitter.seedOffset = mount.seedOffset;
                emitter.ConfigureSpeedResponse(mount.speedAffectsEmission ? mount.emissionOverSpeed : null,
                    mount.referenceSpeed, mount.minimumEmissionMultiplier);
                emitter.emitting = false;
                emitters[i] = emitter;
                if (hasCustomization) chosenColors[i] = customColor;
            }
        }
        RebindSources();
        host.Register(this);
    }

    private void RebindSources()
    {
        boundModifiers = GlobalTrailSettings.Modifiers;
        for (int i = 0; i < emitters.Length; i++)
        {
            var emitter = emitters[i];
            if (emitter == null) continue;
            var profile = ProfileFor(i);
            var target = profile != null
                ? host.GetSystemWithModifiers(profile, chosenColors[i].HasValue ? (Color?)chosenColors[i].Value : null, boundModifiers)
                : null;
            if (emitter.system != target) emitter.BindSystem(target, owner);
            emitter.enabled = target != null && isActiveAndEnabled;
        }
        RefreshEmission();
    }

    /// <summary>Runtime choice only; old particles retain their birth palette and normal lifetime.</summary>
    public void SetBaseColor(Color color)
    {
        if (emitters == null) Initialize();
        if (emitters == null) return;
        for (int i = 0; i < emitters.Length; i++) SetSourceBaseColor(i, color);
    }

    public void SetSourceBaseColor(int sourceIndex, Color color)
    {
        if (emitters == null) Initialize();
        if (emitters == null || sourceIndex < 0 || sourceIndex >= emitters.Length)
            throw new ArgumentOutOfRangeException(nameof(sourceIndex));
        var emitter = emitters[sourceIndex];
        if (emitter == null) return;
        var profile = ProfileFor(sourceIndex);
        if (profile == null || profile.paletteMode != PixelTrailPaletteMode.Generated) return;
        Color32 bytes = color;
        if (chosenColors[sourceIndex].HasValue && chosenColors[sourceIndex].Value.Equals(bytes)) return;
        chosenColors[sourceIndex] = bytes;
        if (!isActiveAndEnabled || !CanEmit(sourceIndex)) return;
        var target = host.GetSystemWithModifiers(profile, (Color)bytes, GlobalTrailSettings.Modifiers);
        if (target != emitter.system) emitter.BindSystem(target, owner);
    }

    public void SetSelectedShip(bool active)
    {
        if (selected != active && emitters != null)
            for (int i = 0; i < emitters.Length; i++)
                if (emitters[i] != null) emitters[i].ResetPath();
        selected = active;
        RefreshEmission();
    }

    public void ApplyTrail(PixelTrailCatalog catalog, ShipTrailSettings settings)
    {
        string id = string.IsNullOrEmpty(settings?.styleId) ? "none" : settings.styleId;
        var style = catalog != null ? catalog.Find(id) : null;
        if (catalog == null)
            Debug.LogError("Ship trail customization requires a catalog on its hull content.", this);
        else if (style == null)
            Debug.LogWarning($"Saved trail '{id}' is missing from catalog '{catalog.name}'; emission is disabled.", this);
        hasCustomization = true;
        customProfile = style?.profile;
        customColor = settings != null ? (Color32)settings.baseColor : (Color32)new ShipTrailSettings().baseColor;
        // An inactive ship remembers the choice and resolves its host on enable.
        if (emitters == null)
        {
            if (isActiveAndEnabled) Initialize();
            return;
        }
        for (int i = 0; i < chosenColors.Length; i++) chosenColors[i] = customColor;
        if (isActiveAndEnabled) RebindSources();
    }

    private void Update()
    {
        if (emitters != null && !boundModifiers.Equals(GlobalTrailSettings.Modifiers)) RebindSources();
        else RefreshEmission();
    }

    public void RefreshTrailSettings()
    {
        if (emitters == null) return;
        for (int i = 0; i < emitters.Length; i++)
        {
            var mount = mounts[i];
            if (emitters[i] == null || mount == null) continue;
            emitters[i].seedOffset = mount.seedOffset;
            emitters[i].ConfigureSpeedResponse(mount.speedAffectsEmission ? mount.emissionOverSpeed : null,
                mount.referenceSpeed, mount.minimumEmissionMultiplier);
        }
        RebindSources();
    }
    private void RefreshEmission()
    {
        if (emitters == null) return;
        for (int i = 0; i < emitters.Length; i++)
            if (emitters[i] != null && mounts[i] != null)
            {
                emitters[i].intensityMultiplier = PixelTrailModifiers.NonNegative(GlobalTrailSettings.baseIntensity)
                    * PixelTrailModifiers.NonNegative(mounts[i].intensityMultiplier);
                emitters[i].overrideDirection = mounts[i].overrideDirection;
                emitters[i].localDirection = mounts[i].emissionDirection;
                emitters[i].emitting = selected && isActiveAndEnabled && CanEmit(i) && emitters[i].system != null;
            }
    }

    private void OnDisable()
    {
        SetSelectedShip(false);
        if (emitters != null)
            for (int i = 0; i < emitters.Length; i++)
                if (emitters[i] != null)
                {
                    emitters[i].enabled = false;
                    emitters[i].BindSystem(null, owner);
                }
        if (host != null) host.Unregister(this);
    }

    private void OnDestroy()
    {
        if (emitters == null) return;
        for (int i = 0; i < emitters.Length; i++)
            if (emitters[i] != null)
            {
                emitters[i].emitting = false;
                emitters[i].BindSystem(null, owner);
            }
    }
}

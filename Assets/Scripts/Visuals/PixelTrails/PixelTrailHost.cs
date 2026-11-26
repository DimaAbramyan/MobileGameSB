using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Owned by one player/scene context. Detached profile groups outlive individual ships.</summary>
[DisallowMultipleComponent]
public sealed class PixelTrailHost : MonoBehaviour
{
    [SerializeField] private PlayerController player;
    private readonly struct GroupKey : System.IEquatable<GroupKey>
    {
        public readonly PixelTrailProfile Profile;
        public readonly PixelTrailPalette Palette;
        public readonly PixelTrailModifiers Modifiers;
        public GroupKey(PixelTrailProfile profile, PixelTrailPalette palette, PixelTrailModifiers modifiers)
        { Profile = profile; Palette = palette; Modifiers = modifiers; }
        public bool Equals(GroupKey other) => ReferenceEquals(Profile, other.Profile)
            && Palette.Equals(other.Palette) && Modifiers.Equals(other.Modifiers);
        public override bool Equals(object obj) => obj is GroupKey other && Equals(other);
        public override int GetHashCode() => unchecked((Profile.GetInstanceID() * 397 ^ Palette.GetHashCode()) * 397 ^ Modifiers.GetHashCode());
    }
    private readonly Dictionary<GroupKey, PixelTrailSystem> systems = new(4);
    private readonly struct PaletteKey : System.IEquatable<PaletteKey>
    {
        private readonly PixelTrailProfile profile;
        private readonly Color32 color;
        public PaletteKey(PixelTrailProfile profile, Color? chosenColor)
        {
            this.profile = profile;
            color = chosenColor ?? profile.baseColor;
            if (profile.paletteMode == PixelTrailPaletteMode.Preset) color = default;
        }
        public bool Equals(PaletteKey other) => ReferenceEquals(profile, other.profile) && color.Equals(other.color);
        public override bool Equals(object obj) => obj is PaletteKey other && Equals(other);
        public override int GetHashCode() => unchecked(profile.GetInstanceID() * 397 ^ color.GetHashCode());
    }
    // Bounded per-host cache: shared engines and repeat UI selections reuse the same immutable palette.
    private readonly Dictionary<PaletteKey, PixelTrailPalette> palettes = new(64);
    private readonly Queue<PaletteKey> paletteOrder = new(64);
    private readonly Dictionary<PixelTrailProfile, Material> materials = new(4);
    private readonly List<GroupKey> retired = new(8);
    private readonly List<ShipPixelTrailController> ships = new(4);
    public int SystemCount => systems.Count;
    public bool IsPreview { get; set; }
    public int PreviewLayer { get; set; } = 12;

    private void Awake() { if (player == null) TryGetComponent(out player); }
    private void OnEnable()
    {
        if (player != null) player.OnCurrentShipChanged += OnShipChanged;
        OnShipChanged(player != null ? player.CurrentShip : null);
    }
    private void OnDisable()
    {
        if (player != null) player.OnCurrentShipChanged -= OnShipChanged;
        for (int i = 0; i < ships.Count; i++) ships[i].SetSelectedShip(false);
    }
    public void Register(ShipPixelTrailController ship)
    {
        if (!ships.Contains(ship)) ships.Add(ship);
        ship.SetSelectedShip(isActiveAndEnabled && (player == null || player.CurrentShip == ship.Owner));
    }
    public void Unregister(ShipPixelTrailController ship) => ships.Remove(ship);
    private void OnShipChanged(ParentShip current)
    {
        for (int i = 0; i < ships.Count; i++)
            if (ships[i] != null) ships[i].SetSelectedShip(player == null || ships[i].Owner == current);
    }
    public PixelTrailSystem GetSystem(PixelTrailProfile profile)
        => GetSystemWithColor(profile, null);
    public PixelTrailSystem GetSystemWithColor(PixelTrailProfile profile, Color? baseColor)
        => GetSystemWithModifiers(profile, baseColor, PixelTrailModifiers.Identity);

    public PixelTrailSystem GetSystemWithModifiers(PixelTrailProfile profile, Color? baseColor, PixelTrailModifiers modifiers)
    {
        if (profile == null || !profile.IsValid || profile.material.shader.name != "Game/Pixel Trail")
        { Debug.LogError("Ship trails require a valid profile and the Game/Pixel Trail shader for projectile underlay.", this); return null; }
        var request = new PaletteKey(profile, baseColor);
        if (!palettes.TryGetValue(request, out var palette))
        {
            palette = PixelTrailPalette.Create(profile, baseColor);
            if (palettes.Count >= 64) palettes.Remove(paletteOrder.Dequeue());
            palettes.Add(request, palette);
            paletteOrder.Enqueue(request);
        }
        var key = new GroupKey(profile, palette, modifiers);
        if (systems.TryGetValue(key, out var existing) && existing != null) return existing;
        var root = new GameObject(profile.name + " (World Trail)"); root.SetActive(false);
        SceneManager.MoveGameObjectToScene(root, gameObject.scene);
        var system = root.AddComponent<PixelTrailSystem>(); system.SetProfileBeforeInitialization(profile);
        system.SetModifiersBeforeInitialization(modifiers);
        if(IsPreview){root.layer=PreviewLayer;system.useUnscaledPreviewTime=true;}
        root.GetComponent<PixelTrailRenderer>().SetRuntimePalette(palette);
        root.SetActive(true);
        if (!materials.TryGetValue(profile, out var material))
        {
            material = new Material(profile.material) { name = profile.material.name + " (Host Underlay)", renderQueue = PixelTrailRenderer.ShipTrailRenderQueue };
            materials.Add(profile, material);
        }
        var renderer = root.GetComponent<PixelTrailRenderer>();
        renderer.SetRuntimePalette(palette); renderer.UseShipProjectileUnderlay(profile, material);
        systems[key] = system;
        return system;
    }
    public void ClearTrails()
    {
        foreach (var system in systems.Values)
            if (system != null) system.Clear();
    }
    private void LateUpdate()
    {
        retired.Clear();
        foreach (var pair in systems)
            if (pair.Value == null || pair.Value.EmitterCount == 0 && pair.Value.Buffer.Count == 0 && !pair.Value.Buffer.HasLiveVisuals) retired.Add(pair.Key);
        for (int i = 0; i < retired.Count; i++)
        {
            var system = systems[retired[i]]; systems.Remove(retired[i]);
            if (system != null) { system.gameObject.SetActive(false); Destroy(system.gameObject); }
        }
    }
    private void OnDestroy()
    {
        foreach (var pair in systems)
            if (pair.Value != null)
            {
                if (Application.isPlaying) Destroy(pair.Value.gameObject); else DestroyImmediate(pair.Value.gameObject);
            }
        foreach (var material in materials.Values)
            if (Application.isPlaying) Destroy(material); else DestroyImmediate(material);
        materials.Clear(); systems.Clear(); ships.Clear(); palettes.Clear(); paletteOrder.Clear();
    }
}

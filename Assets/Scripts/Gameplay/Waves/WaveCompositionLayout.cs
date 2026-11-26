using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class WaveCompositionSlot
{
    [SerializeField] private string id;
    [SerializeField] private GameObject subWave;
    [SerializeField, Min(1)] private int sourceVersion = 1;
    [SerializeField, Tooltip("Slot X relative to gameplay center, as a fraction of width. Y adds a fraction of height to the authored route.")]
    private Vector2 normalizedTranslation;
    [SerializeField] private Vector2 worldOffset;
    [SerializeField, Tooltip("Align the authored formation center X with the slot. This applies one translation to the complete subwave, including its entry route.")]
    private bool centerFormationOnSlotX = true;
    [SerializeField, Min(0)] private float startDelay;
    [SerializeField] private bool useWorldAnchor;
    [SerializeField] private Vector3 worldAnchor;

    public string Id => id;
    public GameObject SubWave => subWave;
    public int SourceVersion => sourceVersion;
    public bool CenterFormationOnSlotX => centerFormationOnSlotX;
    public float StartDelay => startDelay;
    public bool UseWorldAnchor => useWorldAnchor;
    public Vector3 WorldAnchor => worldAnchor;
    public static WaveCompositionSlot AtWorldAnchor(string id, GameObject source, Vector3 anchor, float delay, int version = 1)
        => new(id, source, Vector2.zero, version: version) { useWorldAnchor = true, worldAnchor = anchor, startDelay = delay };
    public WaveCompositionSlot(string id, GameObject source, Vector2 translation, Vector2 offset = default, int version = 1)
    { this.id = id; subWave = source; normalizedTranslation = translation; worldOffset = offset; sourceVersion = version; }
    public Vector3 ResolveTranslation(Rect bounds) => new(
        normalizedTranslation.x * bounds.width + worldOffset.x,
        normalizedTranslation.y * bounds.height + worldOffset.y, 0f);
    internal bool IsFinite => float.IsFinite(normalizedTranslation.x) && float.IsFinite(normalizedTranslation.y)
        && float.IsFinite(worldOffset.x) && float.IsFinite(worldOffset.y)
        && float.IsFinite(startDelay) && startDelay >= 0 && float.IsFinite(worldAnchor.x) && float.IsFinite(worldAnchor.y) && float.IsFinite(worldAnchor.z);
}

[CreateAssetMenu(menuName = "Waves/Composition Layout", fileName = "Flanks")]
public sealed class WaveCompositionLayout : ScriptableObject
{
    [SerializeField] private List<WaveCompositionSlot> slots = new();
    public IReadOnlyList<WaveCompositionSlot> Slots => slots;
    public int Revision { get; private set; }
    public void Configure(IEnumerable<WaveCompositionSlot> values)
    { slots = new List<WaveCompositionSlot>(values); Revision++; }
    private void OnValidate() => Revision++;

    public bool TryValidate(out string error)
    {
        if (slots == null || slots.Count == 0) { error = "No composition slots configured."; return false; }
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var slot in slots)
        {
            if (slot == null || string.IsNullOrWhiteSpace(slot.Id) || !ids.Add(slot.Id))
            { error = "Every slot needs a unique, non-empty identifier."; return false; }
            if (!slot.IsFinite || slot.SourceVersion < 1)
            { error = slot.Id + ": invalid translation or source version."; return false; }
            if (!TryValidateSource(slot.SubWave, out error)) { error = slot.Id + ": " + error; return false; }
        }
        error = null;
        return true;
    }
    public static bool TryValidateSource(GameObject prefab, out string error)
    {
        if (prefab == null || !prefab.TryGetComponent(out DirectedEnemySubWave source))
        { error = "Assign a DirectedEnemySubWave prefab object."; return false; }
        if (!source.TryValidateCompositionTranslation(out error)) return false;
        var coordinator = source.GetComponentInParent<WaveAttackCoordinator>(true);
        if (coordinator != null && coordinator.enabled && coordinator.Settings.enabled && coordinator.Settings.groups.Count > 0)
        { error = "Source depends on a parent Attack Coordinator. Reuse its complete Wave or author a standalone source."; return false; }
        error = null; return true;
    }
}

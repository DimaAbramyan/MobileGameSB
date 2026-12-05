using System;
using System.Collections.Generic;
using UnityEngine;

[Flags]
public enum SubwaveSizeCategories { None = 0, Small = 1, Medium = 2, Large = 4, All = 7 }
public enum SubwaveSizeCategory { Small, Medium, Large }
public enum WaveBlueprintSourceMode { LegacyPrototype, Catalog }
public enum SubwaveSelectionMode { AutoSelect, FixedSource }

[Flags]
public enum SubwaveRole
{
    None = 0,
    Pressure = 1 << 0,
    AreaDenial = 1 << 1,
    DirectChallenge = 1 << 2,
    Popcorn = 1 << 3
}

// Coordinates are authored, never inferred from formation, sprite bounds or simulation.
// Local cell edges use integer coordinates; Anchor maps the source formation centroid to the field.
[CreateAssetMenu(menuName = "Waves/Subwave Definition", fileName = "Subwave")]
public sealed class SubwaveDefinition : ScriptableObject
{
    [SerializeField] private string contentId;
    [SerializeField, Min(1)] private int contentVersion = 1;
    [SerializeField] private string displayName = "Subwave";
    [SerializeField] private GameObject sourcePrefab;
    [SerializeField] private bool enabledForGeneration = true;
    [SerializeField] private Vector2Int[] footprintMask = Array.Empty<Vector2Int>();
    [SerializeField] private Vector2 anchor = new(.5f, .5f);
    [SerializeField] private SubwaveSizeCategory sizeCategory;
    [SerializeField, Tooltip("Functional roles used by composition filters. They do not change combat behavior.")]
    private SubwaveRole roles;
    [SerializeField, Min(0)] private int maxInstancesPerComposition;
    [SerializeField, Min(1)] private int budgetCost = 1;
    [SerializeField, Min(0)] private float selectionWeight = 1f;
    public string ContentId => contentId;
    public int ContentVersion => contentVersion;
    public string DisplayName => displayName;
    public GameObject SourcePrefab => sourcePrefab;
    public bool Enabled => enabledForGeneration;
    public IReadOnlyList<Vector2Int> FootprintMask => footprintMask;
    public Vector2 Anchor => anchor;
    public SubwaveSizeCategory SizeCategory => sizeCategory;
    public SubwaveRole Roles => roles;
    public int MaxInstancesPerComposition => maxInstancesPerComposition;
    public int BudgetCost => budgetCost;
    public float SelectionWeight => selectionWeight;
    internal bool MatchesRoles(SubwaveRole allowedRoles) => allowedRoles == SubwaveRole.None || (roles & allowedRoles) != 0;
    public void NewIdentity() { contentId = Guid.NewGuid().ToString("N"); contentVersion = 1; }
    public void Initialize(GameObject source, string label)
    { NewIdentity(); sourcePrefab = source; displayName = label; footprintMask = Array.Empty<Vector2Int>(); }
    public void SetGeometry(IEnumerable<Vector2Int> cells, Vector2 value)
    { footprintMask = new List<Vector2Int>(cells).ToArray(); anchor = value; }
    public List<string> Validate(bool checkSource = true)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(contentId) || contentVersion < 1) errors.Add("Missing ContentId or invalid ContentVersion.");
        if (string.IsNullOrWhiteSpace(displayName)) errors.Add("DisplayName is empty.");
        if (!Enum.IsDefined(typeof(SubwaveSizeCategory), sizeCategory) || maxInstancesPerComposition < 0) errors.Add("Invalid size category or instance limit.");
        if (footprintMask == null || footprintMask.Length == 0 || footprintMask.Length > WaveCompositionField.DefaultCellCount)
            errors.Add($"Footprint Mask must contain 1..{WaveCompositionField.DefaultCellCount} manually painted cells.");
        else
        {
            var unique = new HashSet<Vector2Int>();
            foreach (var cell in footprintMask)
                if (Math.Abs((long)cell.x) > 325 || Math.Abs((long)cell.y) > 325 || !unique.Add(cell))
                    errors.Add("Invalid or duplicate local footprint cell (coordinate range -325..325).");
            var unseen = new HashSet<Vector2Int>(unique); var queue = new Queue<Vector2Int>();
            queue.Enqueue(footprintMask[0]); unseen.Remove(footprintMask[0]);
            while (queue.Count > 0)
            {
                var p = queue.Dequeue(); Visit(p + Vector2Int.left); Visit(p + Vector2Int.right); Visit(p + Vector2Int.up); Visit(p + Vector2Int.down);
            }
            if (unseen.Count != 0) errors.Add("Footprint Mask must be connected by four directions.");
            if (!float.IsFinite(anchor.x) || !float.IsFinite(anchor.y) || Math.Abs(anchor.x) > 326 || Math.Abs(anchor.y) > 326
                || !unique.Contains(new Vector2Int(Mathf.FloorToInt(anchor.x), Mathf.FloorToInt(anchor.y))))
                errors.Add("Anchor must lie inside a painted footprint cell (grid-edge coordinates).");
            void Visit(Vector2Int p) { if (unseen.Remove(p)) queue.Enqueue(p); }
        }
        if (checkSource && !WaveCompositionLayout.TryValidateSource(sourcePrefab, out string reason)) errors.Add(reason);
        return errors;
    }
    public RectInt MaskBounds
    {
        get
        {
            if (footprintMask == null || footprintMask.Length == 0) return new RectInt(0, 0, 0, 0);
            var min = footprintMask[0]; var max = min;
            foreach (var p in footprintMask) { min = Vector2Int.Min(min, p); max = Vector2Int.Max(max, p); }
            return new RectInt(min, max - min + Vector2Int.one);
        }
    }
}


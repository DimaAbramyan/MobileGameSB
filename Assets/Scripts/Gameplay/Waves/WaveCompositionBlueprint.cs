using System;
using System.Collections.Generic;
using UnityEngine;

public enum WaveBlueprintCellType { Empty, Free, Linked }
public enum WaveBlueprintPartitionMode { AutoPartition, ManualPartition }

[Serializable]
public struct WaveBlueprintCell
{
    public WaveBlueprintCellType type;
    public string groupId;
}

[Serializable]
public struct WaveBlueprintSpawnRange
{
    [Min(0)] public float min, max;
    public WaveBlueprintSpawnRange(float min, float max) { this.min = min; this.max = max; }
    public bool IsValid => float.IsFinite(min) && float.IsFinite(max) && min >= 0 && max >= min;
}

[Serializable]
public sealed class WaveBlueprintMask
{
    public string id = "Prototype rectangle";
    public Vector2Int[] cells = { Vector2Int.zero, Vector2Int.right, Vector2Int.up, Vector2Int.one };
}

[Serializable]
public sealed class WaveBlueprintFillSettings
{
    [Tooltip("Geometry-only prototype masks, not enemy count, cost or inferred formation bounds.")]
    public List<WaveBlueprintMask> masks = new();
    public SubwaveSizeCategories allowedSizes = SubwaveSizeCategories.All;
    public List<string> allowedContentIds = new();
    [Min(0), Tooltip("0 means no minimum.")] public int minSubwaves;
    [Min(0), Tooltip("0 means no count limit.")] public int maxSubwaves = 3;
    [Min(1)] public int maximumAttempts = 4096;
    public bool allowPartial = true;
    public bool leaveUnused = true;
    public WaveBlueprintSpawnRange spawnTime = new(0, 6);
    [Tooltip("Optional explicit test content. No automatic attack selection is performed.")]
    public GameObject source;
    public string sourceContentId;
    [Min(1)] public int sourceVersion = 1;
}

[Serializable]
public sealed class WaveBlueprintSubgroup
{
    public string id;
    public string parentGroupId;
    public List<int> cells = new();
    [Tooltip("Grid edge coordinates: cell (x,y) center is (x+.5,y+.5).")]
    public Vector2 anchor;
    public SubwaveSelectionMode selectionMode;
    public SubwaveDefinition fixedSource;
    public SubwaveSizeCategories allowedSizes = SubwaveSizeCategories.All;
    public bool inheritTime = true;
    public WaveBlueprintSpawnRange spawnTime = new(0, 6);
    public GameObject source;
    public string sourceContentId;
    [Min(1)] public int sourceVersion = 1;
}

[Serializable]
public sealed class WaveBlueprintGroup
{
    public string id;
    public string displayName = "Group";
    public Color color = new(.2f, .6f, .9f);
    public WaveBlueprintPartitionMode mode;
    public WaveBlueprintFillSettings settings = new();
    public List<WaveBlueprintSubgroup> subgroups = new();
}

[Serializable]
public sealed class WaveBlueprintFreeOverride
{
    public string regionId;
    public List<int> exactCells = new();
    public WaveBlueprintFillSettings settings = new();
}

[CreateAssetMenu(menuName = "Waves/Composition Blueprint", fileName = "WaveBlueprint")]
public sealed partial class WaveCompositionBlueprint : ScriptableObject
{
    [SerializeField] private string blueprintId;
    [SerializeField, Min(1)] private int version = 1;
    [SerializeField] private WaveCompositionField field;
    [SerializeField] private WaveBlueprintSourceMode sourceMode;
    [SerializeField] private SubwaveCatalog catalog;
    public WaveBlueprintSourceMode SourceMode => sourceMode;
    public SubwaveCatalog Catalog => catalog;
    public void UseCatalog(SubwaveCatalog value) { catalog = value; sourceMode = WaveBlueprintSourceMode.Catalog; Revision++; }
    [SerializeField, HideInInspector] private WaveBlueprintCell[] cells = Array.Empty<WaveBlueprintCell>();
    [SerializeField] private List<WaveBlueprintGroup> groups = new();
    [SerializeField] private WaveBlueprintFillSettings freeSettings = new();
    [SerializeField] private List<WaveBlueprintFreeOverride> freeOverrides = new();
    public string Id => blueprintId;
    public int Version => version;
    public WaveCompositionField Field => field;
    public IReadOnlyList<WaveBlueprintGroup> Groups => groups;
    public WaveBlueprintFillSettings FreeSettings => freeSettings;
    public List<WaveBlueprintFreeOverride> FreeOverrides => freeOverrides;
    public int Revision { get; private set; }
    public int CellCount => cells?.Length ?? 0;
    public WaveBlueprintCell GetCell(int index) => cells[index];
    public void Initialize(WaveCompositionField value, string id = null)
    {
        field = value; blueprintId = id ?? Guid.NewGuid().ToString("N"); version = 1;
        cells = new WaveBlueprintCell[value.CellCount]; groups = new(); freeOverrides = new(); freeSettings = new(); Revision++;
    }
    public void SetNewIdentity() { blueprintId = Guid.NewGuid().ToString("N"); version = 1; Revision++; }
    public WaveBlueprintGroup AddGroup(string name)
    {
        var group = new WaveBlueprintGroup { id = Guid.NewGuid().ToString("N"), displayName = name,
            color = Color.HSVToRGB((groups.Count * .27f + .52f) % 1f, .65f, .9f) };
        groups.Add(group); Revision++; return group;
    }
    public void RemoveGroup(string id)
    {
        groups.RemoveAll(g => g.id == id);
        for (int i = 0; i < cells.Length; i++) if (cells[i].groupId == id) SetCell(i, WaveBlueprintCellType.Empty);
        Revision++;
    }
    public WaveBlueprintSubgroup AddSubgroup(WaveBlueprintGroup group)
    {
        var sub = new WaveBlueprintSubgroup { id = Guid.NewGuid().ToString("N"), parentGroupId = group.id };
        group.subgroups.Add(sub); Revision++; return sub;
    }
    public void SetCell(int index, WaveBlueprintCellType type, string groupId = null)
    {
        if (index < 0 || index >= cells.Length) throw new ArgumentOutOfRangeException(nameof(index));
        if (type == WaveBlueprintCellType.Linked && FindGroup(groupId) == null) throw new ArgumentException("Unknown group: " + groupId);
        if (cells[index].type == type && cells[index].groupId == (type == WaveBlueprintCellType.Linked ? groupId : null)) return;
        foreach (var g in groups) foreach (var sub in g.subgroups) sub.cells.Remove(index);
        cells[index] = new WaveBlueprintCell { type = type, groupId = type == WaveBlueprintCellType.Linked ? groupId : null }; Revision++;
    }
    public void SetSubgroupCell(WaveBlueprintGroup group, WaveBlueprintSubgroup sub, int index, bool included)
    {
        if (cells[index].type != WaveBlueprintCellType.Linked || cells[index].groupId != group.id)
            throw new ArgumentException("Subgroup cells must belong to the selected parent group.");
        foreach (var other in group.subgroups) other.cells.Remove(index);
        if (included) sub.cells.Add(index);
        if (sub.cells.Count > 0) sub.anchor = WaveBlueprintGeometry.Anchor(sub.cells, field.Columns);
        Revision++;
    }
    public WaveBlueprintGroup FindGroup(string id) { foreach (var g in groups) if (g.id == id) return g; return null; }
    public List<int> GroupCells(string id)
    { var result = new List<int>(); for (int i = 0; i < cells.Length; i++) if (cells[i].type == WaveBlueprintCellType.Linked && cells[i].groupId == id) result.Add(i); return result; }
    public List<List<int>> FreeRegions()
    {
        var free = new List<int>(); for (int i = 0; i < cells.Length; i++) if (cells[i].type == WaveBlueprintCellType.Free) free.Add(i);
        return WaveBlueprintGeometry.Components(free, field.Columns, field.Rows);
    }
    public void Touch() => Revision++;
    private void OnValidate() => Revision++;
}

public static class WaveBlueprintGeometry
{
    public static List<List<int>> Components(IReadOnlyList<int> input, int width, int height)
    {
        var unseen = new HashSet<int>(input); var result = new List<List<int>>();
        var ordered = new List<int>(input); ordered.Sort(); var queue = new Queue<int>();
        foreach (int first in ordered)
        {
            if (!unseen.Remove(first)) continue;
            var component = new List<int>(); queue.Enqueue(first);
            while (queue.Count > 0)
            {
                int i = queue.Dequeue(); component.Add(i);
                Visit(i % width > 0 ? i - 1 : -1); Visit(i % width < width - 1 ? i + 1 : -1);
                Visit(i >= width ? i - width : -1); Visit(i < width * (height - 1) ? i + width : -1);
            }
            component.Sort(); result.Add(component);
        }
        return result;
        void Visit(int i) { if (i >= 0 && unseen.Remove(i)) queue.Enqueue(i); }
    }
    public static Vector2 Anchor(IReadOnlyList<int> cells, int width)
    {
        Vector2 center = Vector2.zero;
        foreach (int i in cells) center += new Vector2(i % width + .5f, i / width + .5f);
        center /= Mathf.Max(1, cells.Count);
        int index = Mathf.FloorToInt(center.y) * width + Mathf.FloorToInt(center.x);
        for (int i = 0; i < cells.Count; i++) if (cells[i] == index) return center;
        float best = float.PositiveInfinity; Vector2 anchor = center;
        foreach (int i in cells) { var p = new Vector2(i % width + .5f, i / width + .5f); float d = (p - center).sqrMagnitude; if (d < best) { best = d; anchor = p; } }
        return anchor;
    }
    public static ulong Hash(string text)
    { unchecked { ulong h = 14695981039346656037UL; foreach (char c in text) h = (h ^ c) * 1099511628211UL; return h; } }
    public static string RegionId(IReadOnlyList<int> cells) => "free-" + Hash(string.Join(",", cells)).ToString("x16");
    public static bool Same(IReadOnlyList<int> a, IReadOnlyList<int> b)
    { if (a.Count != b.Count) return false; for (int i = 0; i < a.Count; i++) if (a[i] != b[i]) return false; return true; }
}

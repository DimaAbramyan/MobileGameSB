using System;
using System.Collections.Generic;
using UnityEngine;

public enum WaveBlueprintCellType { Empty, Free, Linked }
public enum WaveBlueprintPartitionMode { AutoPartition, ManualPartition }
public enum WaveBlueprintRotation { Degrees0, Degrees90, Degrees180, Degrees270 }
[Flags]
public enum WaveBlueprintGridOffset { None = 0, X = 1, Y = 2 }

[Serializable]
public struct WaveBlueprintOrientation
{
    public bool mirrorX, mirrorY;
    public WaveBlueprintRotation rotation;

    public bool IsValid => (uint)rotation <= 3;
    public bool IsIdentity => !mirrorX && !mirrorY && rotation == WaveBlueprintRotation.Degrees0;

    public Vector2 Apply(Vector2 delta)
    {
        if (mirrorX) delta.x = -delta.x;
        if (mirrorY) delta.y = -delta.y;
        return rotation switch
        {
            WaveBlueprintRotation.Degrees90 => new Vector2(-delta.y, delta.x),
            WaveBlueprintRotation.Degrees180 => -delta,
            WaveBlueprintRotation.Degrees270 => new Vector2(delta.y, -delta.x),
            _ => delta
        };
    }

    internal WaveBlueprintOrientation Then(WaveBlueprintOrientation next)
    {
        // Normalize Mirror Y to Mirror X followed by a half turn.
        int firstTurns = (int)rotation + (mirrorY ? 2 : 0);
        int nextTurns = (int)next.rotation + (next.mirrorY ? 2 : 0);
        bool nextReflects = next.mirrorX ^ next.mirrorY;
        return new WaveBlueprintOrientation
        {
            mirrorX = mirrorX ^ mirrorY ^ nextReflects,
            rotation = (WaveBlueprintRotation)((nextTurns + (nextReflects ? -firstTurns : firstTurns)) & 3)
        };
    }

    internal Vector3 MapOffset(Vector3 offset, Vector2 cellSize)
    {
        Vector2 grid = new(offset.x / cellSize.x, offset.y / cellSize.y);
        Vector2 mapped = Vector2.Scale(Apply(grid), cellSize);
        return new Vector3(mapped.x, mapped.y, offset.z);
    }
}

[Serializable]
public struct WaveBlueprintCell
{
    public WaveBlueprintCellType type;
    public string groupId;
    public bool copy;
    public int sourceCell;
    public WaveBlueprintOrientation orientation;
    public WaveBlueprintGridOffset gridOffset;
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
    [Tooltip("None disables the filter. A subwave must have at least one selected role.")]
    public SubwaveRole allowedRoles;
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
    [Tooltip("None adds no subgroup filter. Selected roles are checked in addition to the parent group's filter.")]
    public SubwaveRole allowedRoles;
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
    public bool copy;
    public string sourceGroupId;
    public WaveBlueprintOrientation orientation;
    public WaveBlueprintGridOffset gridOffset;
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
    [SerializeField] private bool budgetEnabled;
    [SerializeField, Min(0)] private int minBudget;
    [SerializeField, Min(0)] private int maxBudget = WaveCompositionField.DefaultCellCount;
    [SerializeField, Range(0f, 1f)] private float minimumBudgetUtilization = .8f;
    [SerializeField, Min(1)] private int maximumGenerationAttempts = 32;
    [SerializeField, Min(0)] private float selectionWeight = 1f;
    public WaveBlueprintSourceMode SourceMode => sourceMode;
    public SubwaveCatalog Catalog => catalog;
    public bool BudgetEnabled => budgetEnabled;
    public int MinBudget => minBudget;
    public int MaxBudget => maxBudget;
    public float MinimumBudgetUtilization => minimumBudgetUtilization;
    public int MaximumGenerationAttempts => maximumGenerationAttempts;
    public float SelectionWeight => selectionWeight;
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
    public WaveBlueprintGridOffset GetGridOffset(int index)
    {
        var cell = cells[index];
        return cell.type == WaveBlueprintCellType.Linked
            ? FindGroup(cell.groupId)?.gridOffset ?? WaveBlueprintGridOffset.None : cell.gridOffset;
    }

    public void SetCell(int index, WaveBlueprintCellType type, string groupId = null, WaveBlueprintGridOffset gridOffset = default)
    {
        if (index < 0 || index >= cells.Length) throw new ArgumentOutOfRangeException(nameof(index));
        if (type == WaveBlueprintCellType.Linked && FindGroup(groupId) == null) throw new ArgumentException("Unknown group: " + groupId);
        if (type != WaveBlueprintCellType.Free) gridOffset = default;
        if (cells[index].type == type && cells[index].groupId == (type == WaveBlueprintCellType.Linked ? groupId : null)
            && cells[index].gridOffset == gridOffset) return;
        foreach (var g in groups) foreach (var sub in g.subgroups) sub.cells.Remove(index);
        cells[index] = new WaveBlueprintCell { type = type, groupId = type == WaveBlueprintCellType.Linked ? groupId : null, gridOffset = gridOffset }; Revision++;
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

    public void SetFreeCopy(int index, bool copy, int sourceCell, WaveBlueprintOrientation orientation)
    {
        if (cells[index].type != WaveBlueprintCellType.Free)
            throw new ArgumentException("Only Free cells accept a cell copy source.");
        cells[index].copy = copy;
        cells[index].sourceCell = sourceCell;
        cells[index].orientation = orientation;
        Revision++;
    }

    public WaveBlueprintGroup FindGroup(string id) { foreach (var g in groups) if (g != null && g.id == id) return g; return null; }
    public List<int> GroupCells(string id)
    { var result = new List<int>(); for (int i = 0; i < cells.Length; i++) if (cells[i].type == WaveBlueprintCellType.Linked && cells[i].groupId == id) result.Add(i); return result; }
    public List<List<int>> FreeRegions()
    {
        var regions = new List<List<int>>();
        for (int offset = 0; offset < 4; offset++)
        {
            var free = new List<int>();
            for (int i = 0; i < cells.Length; i++)
                if (cells[i].type == WaveBlueprintCellType.Free && !cells[i].copy && (int)cells[i].gridOffset == offset) free.Add(i);
            regions.AddRange(WaveBlueprintGeometry.Components(free, field.Columns, field.Rows));
        }
        regions.Sort((a, b) => a[0].CompareTo(b[0]));
        return regions;
    }

    public bool CanPlaceCell(int index, WaveBlueprintGridOffset gridOffset) =>
        CanPlace(new[] { index }, gridOffset, new HashSet<int> { index });

    public bool TrySetGroupOffset(WaveBlueprintGroup group, WaveBlueprintGridOffset gridOffset)
    {
        if (!CanSetGroupOffset(group, gridOffset)) return false;
        group.gridOffset = gridOffset;
        Revision++;
        return true;
    }

    public bool CanSetGroupOffset(WaveBlueprintGroup group, WaveBlueprintGridOffset gridOffset)
    {
        var area = GroupCells(group.id);
        return CanPlace(area, gridOffset, new HashSet<int>(area));
    }

    public bool TrySetFreeOffset(IReadOnlyList<int> area, WaveBlueprintGridOffset gridOffset)
    {
        if (!CanPlace(area, gridOffset, new HashSet<int>(area))) return false;
        foreach (int cell in area)
            if (cells[cell].type != WaveBlueprintCellType.Free) return false;
        foreach (int cell in area) cells[cell].gridOffset = gridOffset;
        Revision++;
        return true;
    }

    public bool TryMoveGroup(WaveBlueprintGroup group, Vector2Int delta)
    {
        var source = GroupCells(group.id);
        if (!TryTranslateCells(source, group.gridOffset, delta)) return false;
        int indexDelta = delta.y * field.Columns + delta.x;
        foreach (var sub in group.subgroups)
        {
            for (int i = 0; i < sub.cells.Count; i++) sub.cells[i] += indexDelta;
            sub.anchor += (Vector2)delta;
        }
        Revision++;
        return true;
    }

    public bool TryMoveFreeArea(IReadOnlyList<int> source, Vector2Int delta)
    {
        if (source.Count == 0) return false;
        var offset = GetGridOffset(source[0]);
        foreach (int cell in source)
            if (cells[cell].type != WaveBlueprintCellType.Free || GetGridOffset(cell) != offset) return false;
        if (!TryTranslateCells(source, offset, delta)) return false;

        int indexDelta = delta.y * field.Columns + delta.x;
        var moved = new HashSet<int>(source);
        for (int i = 0; i < cells.Length; i++)
            if (cells[i].type == WaveBlueprintCellType.Free && cells[i].copy && moved.Contains(cells[i].sourceCell))
                cells[i].sourceCell += indexDelta;
        foreach (var item in freeOverrides)
        {
            if (item?.exactCells == null || !WaveBlueprintGeometry.Same(item.exactCells, source)) continue;
            for (int i = 0; i < item.exactCells.Count; i++) item.exactCells[i] += indexDelta;
            item.regionId = WaveBlueprintGeometry.RegionId(item.exactCells);
        }
        Revision++;
        return true;
    }

    private bool TryTranslateCells(IReadOnlyList<int> source, WaveBlueprintGridOffset offset, Vector2Int delta)
    {
        var target = new List<int>(source.Count);
        foreach (int cell in source)
        {
            int x = cell % field.Columns + delta.x, y = cell / field.Columns + delta.y;
            if (x < 0 || x >= field.Columns || y < 0 || y >= field.Rows) return false;
            target.Add(y * field.Columns + x);
        }
        var moved = new HashSet<int>(source);
        foreach (int cell in target)
            if (cells[cell].type != WaveBlueprintCellType.Empty && !moved.Contains(cell)) return false;
        if (!CanPlace(target, offset, moved)) return false;
        var previous = new WaveBlueprintCell[source.Count];
        for (int i = 0; i < source.Count; i++) { previous[i] = cells[source[i]]; cells[source[i]] = default; }
        for (int i = 0; i < target.Count; i++) cells[target[i]] = previous[i];
        return true;
    }

    private bool CanPlace(IReadOnlyList<int> area, WaveBlueprintGridOffset gridOffset, HashSet<int> ignored)
    {
        if (!WaveBlueprintGeometry.ValidOffset(gridOffset)) return false;
        var occupied = new HashSet<Vector2Int>();
        for (int i = 0; i < cells.Length; i++)
            if (cells[i].type != WaveBlueprintCellType.Empty && !ignored.Contains(i))
                WaveBlueprintGeometry.ReserveCell(i, field.Columns, field.Rows, GetGridOffset(i), occupied);
        foreach (int cell in area)
            if (!WaveBlueprintGeometry.ReserveCell(cell, field.Columns, field.Rows, gridOffset, occupied)) return false;
        return true;
    }
    public void Touch() => Revision++;
    private void OnValidate() => Revision++;
}

public static class WaveBlueprintGeometry
{
    public static bool ValidOffset(WaveBlueprintGridOffset offset) => ((int)offset & ~3) == 0;
    public static Vector2 Offset(WaveBlueprintGridOffset offset) =>
        new((int)(offset & WaveBlueprintGridOffset.X) * .5f, ((int)offset >> 1 & 1) * .5f);
    public static WaveBlueprintGridOffset TransformOffset(WaveBlueprintGridOffset offset, WaveBlueprintOrientation orientation) =>
        ((int)orientation.rotation & 1) == 0 ? offset : (WaveBlueprintGridOffset)(((int)offset & 1) << 1 | (int)offset >> 1);

    public static Vector2 CellCenter(int cell, int width, WaveBlueprintGridOffset offset = default) =>
        new Vector2(cell % width + .5f, cell / width + .5f) + Offset(offset);

    internal static bool ReserveCell(int cell, int width, int height, WaveBlueprintGridOffset offset, HashSet<Vector2Int> occupied)
    {
        if (cell < 0 || cell >= width * height || !ValidOffset(offset)) return false;
        int x = 2 * (cell % width) + ((int)offset & 1), y = 2 * (cell / width) + ((int)offset >> 1);
        if (x + 2 > 2 * width || y + 2 > 2 * height) return false;
        // Occupancy uses half-cell squares. Sharing an edge does not consume the same square.
        bool valid = true;
        for (int dy = 0; dy < 2; dy++)
        for (int dx = 0; dx < 2; dx++)
            valid &= occupied.Add(new Vector2Int(x + dx, y + dy));
        return valid;
    }

    internal static Vector2 BoundsCenter(IReadOnlyList<int> cells, int width, WaveBlueprintGridOffset offset = default)
    {
        Vector2 min = CellCenter(cells[0], width), max = min;
        foreach (int cell in cells)
        {
            Vector2 center = CellCenter(cell, width);
            min = Vector2.Min(min, center);
            max = Vector2.Max(max, center);
        }
        return (min + max) * .5f + Offset(offset);
    }

    internal static int MapCell(int cell, int width, int height, Vector2 from, Vector2 to, WaveBlueprintOrientation orientation,
        WaveBlueprintGridOffset sourceOffset = default, WaveBlueprintGridOffset targetOffset = default)
    {
        Vector2 position = to + orientation.Apply(CellCenter(cell, width, sourceOffset) - from) - Offset(targetOffset) - Vector2.one * .5f;
        int x = Mathf.RoundToInt(position.x), y = Mathf.RoundToInt(position.y);
        return Mathf.Abs(position.x - x) < .0001f && Mathf.Abs(position.y - y) < .0001f
            && x >= 0 && x < width && y >= 0 && y < height ? y * width + x : -1;
    }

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

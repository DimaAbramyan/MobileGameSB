using UnityEngine;
using UnityEngine.Rendering;
using System.Collections.Generic;

[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public sealed class PixelTrailRenderer : MonoBehaviour
{
    private Mesh mesh;
    private Vector3[] vertices;
    private Color32[] colors;
    private int[] triangles;
    private int previousCount, writingCount, visualBudget, visualCount;
    private Matrix4x4 toLocal;
    private float worldZ;
    private Dictionary<Vector2Int, int> visibleIndices;
    private Vector2Int[] visibleGrid;
    private float[] visibleBorn;
    private readonly float[] paletteIndices = new float[65];
    private Material ownedMaterial;
    public PixelTrailPalette RuntimePalette { get; private set; }
    public void SetRuntimePalette(PixelTrailPalette palette) => RuntimePalette = palette ?? throw new System.ArgumentNullException(nameof(palette));
    public const int ShipTrailRenderQueue = 3000;
    public const int ShipTrailSortingOrder = -1;
    public int RemainingVisualQuads => Mathf.Min(visualBudget - visualCount, vertices.Length / 4 - writingCount);
    public int VisualQuadCount => visualCount;
    public int VisibleCellCount => previousCount;

    public void UseShipProjectileUnderlay(PixelTrailProfile profile, Material sharedUnderlay = null)
    {
        if (ownedMaterial != null) return;
        if (sharedUnderlay == null) ownedMaterial = new Material(profile.material) { name = profile.material.name + " (Ship Trail Underlay)", renderQueue = ShipTrailRenderQueue };
        var target = GetComponent<MeshRenderer>();
        target.sharedMaterial = sharedUnderlay != null ? sharedUnderlay : ownedMaterial; target.sortingLayerID = 0; target.sortingOrder = ShipTrailSortingOrder;
    }
    public void Initialize(PixelTrailProfile profile)
    {
        RuntimePalette ??= PixelTrailPalette.Create(profile);
        visualBudget = profile.composition != null && profile.composition.effect != PixelTrailVisualEffect.None ? profile.composition.maxVisualQuads : 0;
        int capacity = profile.maxActiveCells + visualBudget;
        mesh = new Mesh { name = "Pixel Trail (runtime)", indexFormat = capacity * 4 > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        mesh.MarkDynamic(); GetComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = GetComponent<MeshRenderer>(); renderer.sharedMaterial = profile.material;
        renderer.sortingLayerName = profile.sortingLayer; renderer.sortingOrder = profile.sortingOrder;
        renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
        vertices = new Vector3[capacity * 4]; colors = new Color32[vertices.Length]; triangles = new int[capacity * 6];
        visibleIndices = new Dictionary<Vector2Int, int>(profile.maxActiveCells);
        visibleGrid = new Vector2Int[profile.maxActiveCells]; visibleBorn = new float[profile.maxActiveCells];
        // Cache normalized palette indices for both the primary flow and visual layers.
        for (int i = 0; i < paletteIndices.Length; i++)
            paletteIndices[i] = profile.colorMode == PixelTrailColorMode.PaletteIndexCurve ? profile.paletteIndexOverLifetime.Evaluate(i / 64f) : i / 64f * 16;
        for (int i = 0; i < capacity; i++)
        {
            int v = i * 4, t = i * 6;
            triangles[t] = v; triangles[t + 1] = v + 2; triangles[t + 2] = v + 1;
            triangles[t + 3] = v; triangles[t + 4] = v + 3; triangles[t + 5] = v + 2;
        }
    }
    public void Clear() { if (mesh != null) mesh.Clear(); previousCount = writingCount = visualCount = 0; }
    public int VisualPaletteIndex(float normalizedAge)
    {
        float sample = Mathf.Clamp01(normalizedAge) * 64; int lower = Mathf.Min((int)sample, 63);
        return Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(paletteIndices[lower], paletteIndices[lower + 1], sample - lower)), 0, 15);
    }
    public void AddVisualPixel(Vector2 center, float size, int paletteIndex, byte alpha = 255)
    {
        if (RemainingVisualQuads <= 0) return;
        Vector2Int grid = PixelTrailBuffer.ToGrid(center, size);
        Color32 color = RuntimePalette[Mathf.Clamp(paletteIndex, 0, 15)]; color.a = alpha;
        WriteQuad(grid.x * size, grid.y * size, size, color); visualCount++;
    }
    private void WriteQuad(float x, float y, float size, Color32 color)
    {
        int v = writingCount++ * 4;
        vertices[v] = toLocal.MultiplyPoint3x4(new Vector3(x, y, worldZ));
        vertices[v + 1] = toLocal.MultiplyPoint3x4(new Vector3(x + size, y, worldZ));
        vertices[v + 2] = toLocal.MultiplyPoint3x4(new Vector3(x + size, y + size, worldZ));
        vertices[v + 3] = toLocal.MultiplyPoint3x4(new Vector3(x, y + size, worldZ));
        colors[v] = colors[v + 1] = colors[v + 2] = colors[v + 3] = color;
    }
    public void Draw(PixelTrailBuffer buffer, PixelTrailProfile profile, float now)
    {
        if (mesh == null || buffer.Count == 0 && !buffer.HasLiveVisuals && previousCount == 0) return;
        if (buffer.Count == 0 && !buffer.HasLiveVisuals) { Clear(); return; }
        toLocal = transform.worldToLocalMatrix; worldZ = profile.worldZ; writingCount = visualCount = 0;
        float gridSize = profile.cellSize, size = gridSize * buffer.ParticleSizeMultiplier;
        float inset = (gridSize - size) * .5f;
        float lifetime = buffer.Lifetime > 0 ? buffer.Lifetime : profile.lifetime;
        visibleIndices.Clear(); int visibleCount = 0;
        for (int i = 0; i < buffer.Count; i++)
        {
            if (!buffer.IsVisible(i, now)) continue;
            var cell = buffer[i];
            if (visibleIndices.TryGetValue(cell.Grid, out int slot)) { visibleBorn[slot] = Mathf.Max(visibleBorn[slot], cell.Born); continue; }
            visibleIndices.Add(cell.Grid, visibleCount); visibleGrid[visibleCount] = cell.Grid; visibleBorn[visibleCount++] = cell.Born;
        }
        for (int i = 0; i < visibleCount; i++)
        {
            float age = now - visibleBorn[i];
            Color32 color = RuntimePalette[profile.colorMode == PixelTrailColorMode.Legacy
                ? Mathf.Clamp(Mathf.FloorToInt(age / lifetime * 16f), 0, 15) : VisualPaletteIndex(age / lifetime)];
            if (profile.fadeMode != PixelTrailFadeMode.Legacy) color.a = 255;
            Vector2Int grid = visibleGrid[i];
            if (buffer.Visuals != null)
            {
                if (!buffer.Visuals.DistortPixel(grid, now, out grid, out var duplicate, out bool copy)) continue;
                if (copy && RemainingVisualQuads > 0)
                {
                    WriteQuad(duplicate.x * gridSize + inset, duplicate.y * gridSize + inset, size, color); visualCount++;
                }
            }
            WriteQuad(grid.x * gridSize + inset, grid.y * gridSize + inset, size, color);
        }
        buffer.Visuals?.Draw(this, now);
        if (writingCount == 0) { Clear(); return; }
        if (previousCount != writingCount) mesh.Clear();
        mesh.SetVertices(vertices, 0, writingCount * 4); mesh.SetColors(colors, 0, writingCount * 4);
        if (previousCount != writingCount) mesh.SetTriangles(triangles, 0, writingCount * 6, 0, false);
        mesh.RecalculateBounds(); previousCount = writingCount;
    }
#if UNITY_EDITOR
    public void ReleaseEditorPreviewResources() => OnDestroy();
#endif
    private void OnDestroy()
    {
        if (ownedMaterial != null) { if (Application.isPlaying) Destroy(ownedMaterial); else DestroyImmediate(ownedMaterial); }
        if (mesh == null) return;
        if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh);
    }
}

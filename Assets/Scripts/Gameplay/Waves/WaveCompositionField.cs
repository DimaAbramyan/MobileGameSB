using UnityEngine;

// Reference geometry measured from the battle layout in width-scaled UI units.
[CreateAssetMenu(menuName = "Waves/Composition Reference Field", fileName = "CompositionField")]
public sealed class WaveCompositionField : ScriptableObject
{
    public const int DefaultColumns = 10;
    public const int DefaultRows = 20;
    public const int DefaultCellCount = DefaultColumns * DefaultRows;
    public static readonly Vector2 DefaultCellSize = new(.6f, .45f);
    private const float LayoutWidth = 1080f;
    private const float LayoutHeight = 1712.3f;
    private const float LayoutYOffset = 37.533f;
    private const float BattleWidth = 5.6f;
    private const float WorldUnitsPerLayoutUnit = BattleWidth / LayoutWidth;

    public static Rect BattleBounds { get; } = new(
        new Vector2(-BattleWidth * .5f, (LayoutYOffset - LayoutHeight * .5f) * WorldUnitsPerLayoutUnit),
        new Vector2(BattleWidth, LayoutHeight * WorldUnitsPerLayoutUnit));

    public static Rect GetBattleScreenRect(int width, int height)
    {
        // Match the width-scaled layout and retain the full arena on short displays.
        float scale = Mathf.Min(width / LayoutWidth, height / LayoutHeight);
        Vector2 size = new(LayoutWidth * scale, LayoutHeight * scale);
        float bottom = Mathf.Clamp((height - size.y) * .5f + LayoutYOffset * scale, 0f, Mathf.Max(0f, height - size.y));
        return new Rect((width - size.x) * .5f, bottom, size.x, size.y);
    }

    public int Columns => DefaultColumns;
    public int Rows => DefaultRows;
    public int CellCount => DefaultCellCount;
    public Vector2 CellSize => DefaultCellSize;
    public Rect Bounds
    {
        get
        {
            Vector2 size = Vector2.Scale(new Vector2(Columns, Rows), CellSize);
            return new Rect(BattleBounds.center - size * .5f, size);
        }
    }
    public Vector2 GridToNormalized(Vector2 grid) => new(grid.x / Columns, grid.y / Rows);
    public Vector3 GridToWorld(Vector2 grid) => (Vector3)(Bounds.min + Vector2.Scale(grid, CellSize));
    public Vector3 CellCenter(int index) => GridToWorld(new Vector2(index % Columns + .5f, index / Columns + .5f));
    public int WorldToCell(Vector3 world)
    {
        Vector2 grid = (Vector2)world - Bounds.min;
        int x = Mathf.FloorToInt(grid.x / CellSize.x), y = Mathf.FloorToInt(grid.y / CellSize.y);
        return x < 0 || y < 0 || x >= Columns || y >= Rows ? -1 : y * Columns + x;
    }
}

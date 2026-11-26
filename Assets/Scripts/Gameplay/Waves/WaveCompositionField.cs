using UnityEngine;

// Explicit shared reference geometry. Never derived from Screen or the expanded camera viewport.
[CreateAssetMenu(menuName = "Waves/Composition Reference Field", fileName = "CompositionField")]
public sealed class WaveCompositionField : ScriptableObject
{
    [SerializeField, Min(1)] private int columns = 13;
    [SerializeField, Min(1)] private int rows = 25;
    [SerializeField] private Vector2 center;
    [SerializeField, Min(.01f)] private float referenceHeight = 10.577776f;
    public int Columns => columns;
    public int Rows => rows;
    public int CellCount => columns * rows;
    public float CellSize => referenceHeight / rows;
    public Rect Bounds => new(center - new Vector2(columns, rows) * CellSize * .5f, new Vector2(columns, rows) * CellSize);
    public Vector2 GridToNormalized(Vector2 grid) => new(grid.x / columns, grid.y / rows);
    public Vector3 GridToWorld(Vector2 grid) => (Vector3)(Bounds.min + Vector2.Scale(GridToNormalized(grid), Bounds.size));
    public Vector3 CellCenter(int index) => GridToWorld(new Vector2(index % columns + .5f, index / columns + .5f));
    public int WorldToCell(Vector3 world)
    {
        Vector2 grid = ((Vector2)world - Bounds.min) / CellSize;
        int x = Mathf.FloorToInt(grid.x), y = Mathf.FloorToInt(grid.y);
        return x < 0 || y < 0 || x >= columns || y >= rows ? -1 : y * columns + x;
    }
}

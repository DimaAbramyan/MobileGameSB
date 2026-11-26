using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>Keeps Skin catalogs on the same grid when the mobile viewport changes size.</summary>
[DisallowMultipleComponent, RequireComponent(typeof(GridLayoutGroup))]
public sealed class CraftCatalogGridLayout : MonoBehaviour
{
    [SerializeField, Min(1)] private int columns = 3;
    [SerializeField, Min(.01f)] private float cellAspect = 1f;
    private GridLayoutGroup grid;
    private RectTransform content;
    public TMP_Text selectedName;

    private void OnEnable() => Refresh();
    private void OnRectTransformDimensionsChange() => Refresh();
    private void OnValidate() => Refresh();
    private void OnTransformChildrenChanged() => Refresh();

    public void Refresh()
    {
        if (grid == null) grid = GetComponent<GridLayoutGroup>();
        if (content == null) content = transform as RectTransform;
        if (grid == null || content == null) return;
        int count = Mathf.Max(1, columns);
        float width = content.rect.width - grid.padding.horizontal - grid.spacing.x * (count - 1);
        if (width <= 0) return;
        grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        grid.constraintCount = count;
        float cellWidth = width / count;
        var viewport = content.parent as RectTransform;
        var scrollRoot = viewport != null ? viewport.parent as RectTransform : null;
        if (scrollRoot != null)
        {
            float available = Mathf.Max(0, scrollRoot.rect.height + viewport.offsetMax.y);
            float twoRows = cellWidth * Mathf.Max(.01f, cellAspect) * 2 + grid.padding.vertical + grid.spacing.y;
            var bottom = viewport.offsetMin;
            float inset = Mathf.Max(0, available - twoRows);
            if (Mathf.Abs(bottom.y - inset) > .05f) { bottom.y = inset; viewport.offsetMin = bottom; }
        }
        if (viewport != null && viewport.rect.height > grid.padding.vertical + grid.spacing.y)
            cellWidth = Mathf.Min(cellWidth, (viewport.rect.height - grid.padding.vertical - grid.spacing.y) / 2f);
        grid.childAlignment = TextAnchor.UpperCenter;
        grid.cellSize = new Vector2(cellWidth, cellWidth * Mathf.Max(.01f, cellAspect));
        if (selectedName != null && isActiveAndEnabled) selectedName.text = "Custom";
        for (int i = 0; i < transform.childCount; i++)
        {
            var card = transform.GetChild(i).GetComponentInChildren<CraftUIButton>(true);
            if (card != null) card.ConfigureSquareThumbnail(selectedName);
        }
    }
}

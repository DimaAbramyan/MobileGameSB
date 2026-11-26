using UnityEngine;
using UnityEngine.UI;

/// <summary>Six Skin categories. Content cards and color editing keep their existing controllers.</summary>
[DisallowMultipleComponent, RequireComponent(typeof(GridLayoutGroup))]
public sealed class CraftSkinCategoryNavigation : MonoBehaviour
{
    public ShipColorPaletteSelectionController picker;
    public CraftCreationFlowController flow;
    public CraftTrailCustomization trails;
    public CraftMaterialCustomization materials;
    public CraftPatternCustomization patterns;
    [Tooltip("Primary, Secondary, Accent, Trail, Material, Pattern (row-major order).")]
    public Button[] categoryButtons = new Button[6];
    public Image[] indicators = new Image[6];
    public Outline[] selectionOutlines = new Outline[6];
    public RectTransform palettePanel;
    private bool resizing;

    private void OnEnable()
    {
        picker.ChannelChanged += ChannelChanged;
        picker.PaletteChanged += PaletteChanged;
        flow.TrailChanged += Refresh;
        flow.SurfaceChanged += Refresh;
        flow.PatternChanged += Refresh;
        flow.HullSelectionChanged += HullChanged;
        RefreshLayout();
        Refresh();
    }

    private void OnDisable()
    {
        picker.ChannelChanged -= ChannelChanged;
        picker.PaletteChanged -= PaletteChanged;
        flow.TrailChanged -= Refresh;
        flow.SurfaceChanged -= Refresh;
        flow.PatternChanged -= Refresh;
        flow.HullSelectionChanged -= HullChanged;
    }

    private void OnRectTransformDimensionsChange() => RefreshLayout();
    private void ChannelChanged(ShipColorPaletteSelectionController.ColorChannel _) => Refresh();
    private void PaletteChanged(ShipColorPalette _) => Refresh();
    private void HullChanged(HullContentDefinition _) => Refresh();

    public void RefreshLayout()
    {
        if (resizing || palettePanel == null) return;
        var rect = (RectTransform)transform;
        var grid = GetComponent<GridLayoutGroup>();
        if (grid == null || rect.rect.width <= 0) return;
        resizing = true;
        float side = (rect.rect.width - grid.padding.horizontal - grid.spacing.x * 2) / 3;
        grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        grid.constraintCount = 3;
        grid.cellSize = Vector2.one * side;
        float height = side * 2 + grid.spacing.y + grid.padding.vertical;
        rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
        var top = palettePanel.offsetMax;
        top.y = -height - 12;
        palettePanel.offsetMax = top;
        resizing = false;
    }

    public void Refresh()
    {
        var palette = picker.Palette;
        indicators[0].color = palette.primary;
        indicators[1].color = palette.secondary;
        indicators[2].color = palette.accent;
        var trail = flow.SelectedTrail;
        indicators[3].sprite = trails.catalog.Find(trail.styleId)?.icon;
        indicators[3].color = Color.white;
        var surface = materials.catalog.Resolve(flow.SelectedSurface);
        indicators[4].sprite = surface != null ? surface.thumbnail : null;
        indicators[4].color = Color.white;
        var pattern = patterns.catalog.Resolve(flow.SelectedPattern);
        indicators[5].sprite = pattern != null ? pattern.thumbnail : null;
        indicators[5].color = Color.white;
        for (int i = 0; i < selectionOutlines.Length; i++)
            selectionOutlines[i].enabled = i == (int)picker.SelectedChannel;
    }
}

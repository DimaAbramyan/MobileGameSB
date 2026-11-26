using UnityEngine;
using UnityEngine.UI;

/// <summary>Stats on the left, portrait on the right; stacks only when both cannot remain readable.</summary>
[AddComponentMenu("Layout/Hangar Overview Layout")]
public sealed class HangarOverviewLayout : LayoutGroup
{
    [SerializeField, Min(0)] private float spacing = 24;
    [SerializeField, Min(200)] private float sideBySideMinWidth = 520;
    [SerializeField, Range(.2f, .5f)] private float portraitFraction = .36f;
    [SerializeField] private Vector2 portraitHeightRange = new Vector2(240, 380);

    private float AvailableWidth => Mathf.Max(0, rectTransform.rect.width - padding.horizontal);
    private bool SideBySide => AvailableWidth >= sideBySideMinWidth;
    private float PortraitWidth => SideBySide ? AvailableWidth * portraitFraction : AvailableWidth;
    private float PortraitHeight => Mathf.Clamp(PortraitWidth, portraitHeightRange.x, portraitHeightRange.y);
    private float StatsHeight => rectChildren.Count > 0 ? LayoutUtility.GetPreferredHeight(rectChildren[0]) : 0;

    public override void CalculateLayoutInputHorizontal()
    {
        base.CalculateLayoutInputHorizontal();
        SetLayoutInputForAxis(0, 0, 1, 0);
    }
    public override void CalculateLayoutInputVertical()
    {
        float height = SideBySide ? Mathf.Max(StatsHeight, PortraitHeight) : StatsHeight + spacing + PortraitHeight;
        SetLayoutInputForAxis(height + padding.vertical, height + padding.vertical, 0, 1);
    }
    public override void SetLayoutHorizontal()
    {
        if (rectChildren.Count != 2) return;
        float statsWidth = SideBySide ? AvailableWidth - PortraitWidth - spacing : AvailableWidth;
        SetChildAlongAxis(rectChildren[0], 0, padding.left, statsWidth);
        SetChildAlongAxis(rectChildren[1], 0, SideBySide ? padding.left + statsWidth + spacing : padding.left, PortraitWidth);
    }
    public override void SetLayoutVertical()
    {
        if (rectChildren.Count != 2) return;
        SetChildAlongAxis(rectChildren[0], 1, padding.top, StatsHeight);
        SetChildAlongAxis(rectChildren[1], 1, SideBySide ? padding.top : padding.top + StatsHeight + spacing, PortraitHeight);
    }
}

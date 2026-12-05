using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(RectTransform))]
public sealed class ShipVitalSegmentRow : MonoBehaviour
{
    [SerializeField, Min(0f)] private float spacing = 3f;
    private readonly List<ShipVitalSegment> segments = new();
    private int visibleCount;
    private float lastWidth = -1f;
    private float lastSpacing = -1f;
    private int lastCount = -1;

    internal readonly struct Group
    {
        internal readonly int Count;
        internal readonly float Value;
        internal readonly Color Empty, Full;

        internal Group(float capacity, float value, Color empty, Color full)
        {
            Count = capacity > 0f && float.IsFinite(capacity) ? Mathf.CeilToInt(capacity) : 0;
            Value = Mathf.Clamp(value, 0f, Mathf.Max(0f, capacity));
            Empty = empty;
            Full = full;
        }
    }

    internal void Show(ShipVitalSegment prefab, Group first, Group second = default, Group third = default)
    {
        int count = first.Count + second.Count + third.Count;
        while (segments.Count < count)
            segments.Add(Instantiate(prefab, transform, false));

        for (int i = count; i < visibleCount; i++)
            segments[i].gameObject.SetActive(false);
        for (int i = visibleCount; i < count; i++)
            segments[i].gameObject.SetActive(true);

        visibleCount = count;
        Draw(first, 0);
        Draw(second, first.Count);
        Draw(third, first.Count + second.Count);
        Layout();
    }

    private void Draw(Group group, int offset)
    {
        for (int i = 0; i < group.Count; i++)
            segments[offset + i].SetAppearance(group.Empty, group.Full, group.Value - i);
    }

    private void OnRectTransformDimensionsChange() => Layout();

    private void Layout()
    {
        if (visibleCount == 0)
        {
            lastCount = 0;
            return;
        }

        float width = Mathf.Max(0f, ((RectTransform)transform).rect.width);
        if (lastCount == visibleCount && lastWidth == width && lastSpacing == spacing) return;
        lastCount = visibleCount;
        lastWidth = width;
        lastSpacing = spacing;
        // Keep at least one local unit per cell when possible. Beyond that density the gaps disappear.
        float gap = visibleCount > 1
            ? Mathf.Min(Mathf.Max(0f, spacing), Mathf.Max(0f, width - visibleCount) / (visibleCount - 1))
            : 0f;
        double cell = ((double)width - (double)gap * (visibleCount - 1)) / visibleCount;
        for (int i = 0; i < visibleCount; i++)
        {
            float left = (float)(i * (cell + gap));
            segments[i].SetHorizontalBounds(left, Mathf.Min((float)cell, width - left));
        }
    }
}

using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
[RequireComponent(typeof(RectTransform))]
public sealed class ShipVitalSegment : MonoBehaviour
{
    [SerializeField] private Image background;
    [SerializeField] private Image fill;

    internal void SetAppearance(Color emptyColor, Color fullColor, float amount)
    {
        background.color = emptyColor;
        fill.color = fullColor;
        fill.fillAmount = Mathf.Clamp01(amount);
    }

    internal void SetHorizontalBounds(float left, float width)
    {
        var rect = (RectTransform)transform;
        rect.anchorMin = new Vector2(0f, 0f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.offsetMin = new Vector2(left, 0f);
        rect.offsetMax = new Vector2(left + width, 0f);
    }
}

using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class StatusEffectView : MonoBehaviour
{
    [Header("UI")]
    [SerializeField] private Image effectIcon;
    [SerializeField] private Slider durationSlider;

    public PlayerEffect Effect { get; private set; }
    private TMP_Text progressCaption;

    public void Set(PlayerEffect effect, Sprite icon)
    {
        Effect = effect;

        if (effectIcon != null && icon != null)
            effectIcon.sprite = icon;

        Refresh();
    }

    public void Refresh()
    {
        if (Effect == null || durationSlider == null)
            return;

        durationSlider.SetValueWithoutNotify(Effect.ProgressNormalized);
        if (string.IsNullOrEmpty(Effect.ProgressCaption))
            return;

        if (progressCaption == null)
        {
            var label = new GameObject("Progress", typeof(RectTransform));
            label.transform.SetParent(transform, false);
            var rect = (RectTransform)label.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = new Vector2(1f, .36f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            progressCaption = label.AddComponent<TextMeshProUGUI>();
            progressCaption.alignment = TextAlignmentOptions.Center;
            progressCaption.enableAutoSizing = true;
            progressCaption.fontSizeMin = 8f;
            progressCaption.fontSizeMax = 18f;
            progressCaption.raycastTarget = false;
        }

        if (progressCaption.text != Effect.ProgressCaption)
            progressCaption.text = Effect.ProgressCaption;
    }
}

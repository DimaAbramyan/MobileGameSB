using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

public class CraftUIButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
{
    public CraftContentDefinition Content { get; private set; }
    private Action<CraftUIButton, bool> previewEntered, previewExited;
    private bool pointerPreview, navigationPreview;

    public void SetPreviewActions(Action<CraftUIButton, bool> entered, Action<CraftUIButton, bool> exited)
    {
        ReleasePreview(); previewEntered = entered; previewExited = exited;
    }
    public void OnPointerEnter(PointerEventData _) { pointerPreview = true; previewEntered?.Invoke(this, true); }
    public void OnPointerExit(PointerEventData _) { pointerPreview = false; previewExited?.Invoke(this, true); }
    public void OnSelect(BaseEventData _) { navigationPreview = true; previewEntered?.Invoke(this, false); }
    public void OnDeselect(BaseEventData _) { navigationPreview = false; previewExited?.Invoke(this, false); }
    private void OnDisable() => ReleasePreview();
    private void ReleasePreview()
    {
        bool pointer = pointerPreview, navigation = navigationPreview;
        pointerPreview = navigationPreview = false;
        if (pointer) previewExited?.Invoke(this, true);
        if (navigation) previewExited?.Invoke(this, false);
    }
    [SerializeField] private UnityEngine.UI.Image shipSprite;
    [SerializeField] private TextMeshProUGUI shipName;
    [SerializeField] private Button button;
    [SerializeField] private ContentRaritySlotController raritySlotController;
    [SerializeField] private Color selectedColor = new Color(0.35f, 0.8f, 1f, 1f);
    [SerializeField] private Color unavailableColor = new Color(0.48f, 0.5f, 0.52f, 1f);
    [SerializeField] private Color unavailableIconColor = new Color(0.35f, 0.35f, 0.35f, 1f);

    private Action clickAction;
    private Color defaultColor = Color.white;
    private Color defaultShipSpriteColor = Color.white;
    private bool isSelected;
    private bool isAvailable = true;
    private bool isWeaponContent;
    private bool initialized;
    private TMP_Text selectionLabel;
    private Outline selectionOutline;

    public void ConfigureSquareThumbnail(TMP_Text selectedName)
    {
        EnsureInitialized();
        selectionLabel = selectedName;
        if (shipName != null)
        {
            var labelRoot = shipName.transform.parent;
            if (labelRoot != transform && (shipSprite == null || labelRoot != shipSprite.transform.parent)) labelRoot.gameObject.SetActive(false);
            else shipName.gameObject.SetActive(false);
        }
        if (shipSprite != null)
        {
            var panel = shipSprite.transform.parent as RectTransform;
            if (panel != null && panel != transform) Stretch(panel, 6);
            Stretch(shipSprite.rectTransform, 18);
            shipSprite.preserveAspect = true;
            shipSprite.raycastTarget = false;
        }
        if (button != null && button.image != null && selectionOutline == null)
        {
            selectionOutline = button.image.GetComponent<Outline>();
            if (selectionOutline == null) selectionOutline = button.image.gameObject.AddComponent<Outline>();
            selectionOutline.effectColor = selectedColor;
            selectionOutline.effectDistance = new Vector2(4, 4);
        }
        RefreshVisual();
    }
    private static void Stretch(RectTransform rect, float padding)
    {
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.one * padding; rect.offsetMax = Vector2.one * -padding;
    }

    private void Awake() => EnsureInitialized();
    private void OnEnable() => RefreshVisual();

    private void EnsureInitialized()
    {
        if (initialized)
            return;
        initialized = true;

        if (raritySlotController == null)
            raritySlotController = GetComponent<ContentRaritySlotController>();

        if (button == null)
            button = GetComponentInChildren<Button>(true);

        if (button != null)
        {
            if (button.image != null)
                defaultColor = button.image.color;

            button.onClick.AddListener(InvokeClickAction);
        }

        if (shipSprite != null)
            defaultShipSpriteColor = shipSprite.color;
    }

    private void OnDestroy()
    {
        if (button != null)
            button.onClick.RemoveListener(InvokeClickAction);
    }

    public void SetShip(string displayName, Sprite sprite)
    {
        if (shipName != null)
            shipName.text = displayName ?? string.Empty;

        if (shipSprite != null)
            shipSprite.sprite = sprite;
        if (isSelected && isActiveAndEnabled && selectionLabel != null) selectionLabel.text = displayName ?? string.Empty;
    }

    public void SetContent(CraftContentDefinition content)
    {
        EnsureInitialized();
        ReleasePreview();
        Content = content;
        if (content == null)
            return;

        SetShip(content.DisplayName, content.Icon);
        raritySlotController?.Apply(content);
        isWeaponContent = content is WeaponContentDefinition;
        RefreshVisual();
    }

    public void SetClickAction(Action action)
    {
        clickAction = action;
    }

    public void SetSelected(bool isSelected)
    {
        if (this.isSelected && !isSelected && isActiveAndEnabled && selectionLabel != null && shipName != null && selectionLabel.text == shipName.text)
            selectionLabel.text = "Custom";
        this.isSelected = isSelected;
        RefreshVisual();
    }

    public void SetAvailability(bool isAvailable)
    {
        this.isAvailable = isAvailable;
        RefreshVisual();
    }

    public void SetInteractable(bool isInteractable)
    {
        EnsureInitialized();
        if (button != null)
            button.interactable = isInteractable;
    }

    private void InvokeClickAction()
    {
        clickAction?.Invoke();
    }

    private void RefreshVisual()
    {
        // A parent catalog can set availability before this card's Awake.
        // Capture the authored colors before applying any transient locked/selected state.
        EnsureInitialized();
        if (selectionOutline != null) selectionOutline.enabled = isSelected;
        if (isSelected && isActiveAndEnabled && selectionLabel != null && shipName != null) selectionLabel.text = shipName.text;
        if (shipSprite != null)
            shipSprite.color = isAvailable
                ? defaultShipSpriteColor
                : unavailableIconColor;

        raritySlotController?.SetLocked(isWeaponContent && !isAvailable);

        if (button == null || button.image == null)
            return;

        button.image.color = isSelected
            ? selectedColor
            : isAvailable
                ? defaultColor
                : unavailableColor;
    }

    public void SetColorStyle(CraftUIButton source)
    {
        if (source == null)
            throw new ArgumentNullException(nameof(source));
        EnsureInitialized();
        selectedColor = source.selectedColor;
        unavailableColor = source.unavailableColor;
        unavailableIconColor = source.unavailableIconColor;
        defaultShipSpriteColor = source.shipSprite != null ? source.shipSprite.color : Color.white;
        if (source.button != null && source.button.image != null)
        {
            defaultColor = source.button.image.color;
            if (button != null)
            {
                button.colors = source.button.colors;
                button.transition = source.button.transition;
            }
        }
        RefreshVisual();
    }

}

using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

public sealed class CraftTrailCustomization : MonoBehaviour
{
    [SerializeField] private CraftMaterialCustomization materialCustomization;
    public CraftCreationFlowController flow;
    public ShipColorPaletteSelectionController picker;
    public HullPreviewController preview;
    public PixelTrailCatalog catalog;
    public Button trailButton;
    public ScrollRect styleScroll;
    public RectTransform presetContent;
    public RectTransform trailContent;
    [SerializeField] private Image trailColorImage;

    [Header("Standard Craft Cards")]
    [SerializeField] private CraftUIButton styleCardPrefab;
    [SerializeField] private CraftUIButton styleCardColorStyle;
    private RectTransform originalContent;
    private TMP_Text trailLabel;
    private readonly List<CraftUIButton> cards = new();
    [Zenject.InjectOptional] private CosmeticService cosmetics;
    private bool configured;

    private void Awake()
    {
        if (flow == null || picker == null || preview == null || catalog == null
            || trailButton == null || styleScroll == null || presetContent == null || trailContent == null
            || styleCardPrefab == null || styleCardColorStyle == null)
        {
            Debug.LogError("Craft trail customization requires the flow, picker, preview, catalog and existing Skin scroll references.", this);
            enabled = false;
            return;
        }
        if (!catalog.IsConfigurationValid(out string error))
        {
            Debug.LogError(error, catalog);
            enabled = false;
            return;
        }

        originalContent = presetContent;
        trailLabel = trailButton.GetComponentInChildren<TMP_Text>(true);
        if (trailLabel != null && trailButton.GetComponentInParent<CraftSkinCategoryNavigation>(true) == null)
        {
            trailLabel.enableAutoSizing = true;
            trailLabel.fontSizeMin = 28;
            trailLabel.fontSizeMax = 60;
            trailLabel.textWrappingMode = TextWrappingModes.NoWrap;
        }
        for (int i = 0; i < catalog.styles.Length; i++)
            CreateStyleButton(i);
        trailButton.onClick.AddListener(picker.SelectTrail);
        configured = true;
    }

    private void CreateStyleButton(int index)
    {
        PixelTrailStyle style = catalog.styles[index];
        CraftUIButton card = Instantiate(styleCardPrefab, trailContent);
        card.name = "Trail Style - " + style.id;
        card.transform.localScale = Vector3.one;
        card.SetColorStyle(styleCardColorStyle);
        card.SetShip(style.DisplayName, style.icon);
        card.SetAvailability(true);
        card.SetInteractable(true);
        card.SetClickAction(() => SelectStyle(index));
        cards.Add(card);
    }

    private void OnEnable()
    {
        if (!configured)
            return;
        picker.ChannelChanged += Channel;
        picker.TrailColorChanged += ColorChanged;
        if (cosmetics != null) cosmetics.Changed += Refresh;
        flow.TrailChanged += Refresh;
        flow.HullSelectionChanged += HullChanged;
        LocalizationSettings.SelectedLocaleChanged += LocaleChanged;
        Channel(picker.SelectedChannel);
    }

    private void OnDisable()
    {
        if (!configured)
            return;
        picker.ChannelChanged -= Channel;
        picker.TrailColorChanged -= ColorChanged;
        if (cosmetics != null) cosmetics.Changed -= Refresh;
        flow.TrailChanged -= Refresh;
        flow.HullSelectionChanged -= HullChanged;
        LocalizationSettings.SelectedLocaleChanged -= LocaleChanged;
        preview.SetTrailView(false);
        RestoreContent();
    }

    private void OnDestroy()
    {
        if (configured && trailButton != null && picker != null)
            trailButton.onClick.RemoveListener(picker.SelectTrail);
    }

    private void LocaleChanged(Locale _) => Refresh();
    private void HullChanged(HullContentDefinition _) => Refresh();

    private void ColorChanged(Color color)
    {
        var settings = flow.SelectedTrail;
        settings.baseColor = color;
        flow.SetTrailSettings(settings);
    }

    public void SelectStyle(int index)
    {
        if (!configured || index < 0 || index >= catalog.styles.Length)
            return;
        if (cosmetics != null ? !cosmetics.CanEquip(CosmeticType.Trail, catalog.styles[index].id) : catalog.styles[index].requiresUnlock) return;
        var settings = flow.SelectedTrail;
        settings.styleId = catalog.styles[index].id;
        flow.SetTrailSettings(settings);
    }

    private void Channel(ShipColorPaletteSelectionController.ColorChannel channel)
    {
        bool active = channel == ShipColorPaletteSelectionController.ColorChannel.Trail;
        preview.SetTrailView(active);
        presetContent.gameObject.SetActive(!active);
        trailContent.gameObject.SetActive(active);
        styleScroll.content = active ? trailContent : originalContent;
        styleScroll.StopMovement();
        LayoutRebuilder.ForceRebuildLayoutImmediate(styleScroll.content);
        styleScroll.horizontalNormalizedPosition = 0;
        styleScroll.verticalNormalizedPosition = 1;
        Refresh();
        materialCustomization?.ShowForChannel(channel);
    }

    private void RestoreContent()
    {
        styleScroll.StopMovement();
        styleScroll.content = originalContent;
        presetContent.gameObject.SetActive(true);
        trailContent.gameObject.SetActive(false);
    }

    private void Refresh()
    {
        if (!configured)
            return;
        if (trailLabel != null)
            trailLabel.text = trailButton.GetComponentInParent<CraftSkinCategoryNavigation>(true) != null
                ? "Trail" : LocalizationSettings.StringDatabase.GetLocalizedString("UI", "trail.color");
        var settings = flow.SelectedTrail;
        picker.SetTrailColor(settings.baseColor);
        if (trailColorImage != null) trailColorImage.color = settings.baseColor;
        for (int i = 0; i < cards.Count; i++)
        {
            RefreshCard(cards[i], catalog.styles[i].id, catalog.styles[i].id == settings.styleId);
        }
        if (picker.SelectedChannel == ShipColorPaletteSelectionController.ColorChannel.Trail)
            preview.ShowTrail(catalog.Find(settings.styleId)?.profile, settings.baseColor);
    }
    private void RefreshCard(CraftUIButton card, string id, bool selected)
    {
        if (cosmetics != null && cosmetics.TryGet(CosmeticType.Trail, id, out var item))
            CosmeticPresentation.Apply(card, item, cosmetics.Catalog, cosmetics.IsOwned(item), selected);
        else card.SetSelected(selected);
    }
}

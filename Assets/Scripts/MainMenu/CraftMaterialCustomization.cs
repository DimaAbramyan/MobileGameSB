using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public sealed class CraftMaterialCustomization : MonoBehaviour
{
    public CraftCreationFlowController flow;
    public ShipColorPaletteSelectionController picker;
    public ShipSurfaceCatalog catalog;
    [Tooltip("Legacy navigation reference. Materials are opened only from the side panel.")]
    public Button materialButton;
    public Button skinButton;
    public Button effectColorButton;
    public Image effectColorImage;
    public ScrollRect styleScroll;
    public RectTransform materialContent;
    public RectTransform presetContent;
    public RectTransform trailContent;
    public RectTransform channelPanel;
    public RectTransform palettePanel;
    public CraftUIButton cardPrefab;
    public CraftUIButton cardColorStyle;
    public CraftPatternCustomization patternCustomization;
    private readonly List<CraftUIButton> cards = new();
    [Zenject.InjectOptional] private CosmeticService cosmetics;
    private bool configured;
    private ShipColorPaletteSelectionController.ColorChannel lastSkinChannel;

    private void Awake()
    {
        if (flow == null || picker == null || catalog == null || effectColorButton == null
            || styleScroll == null || materialContent == null || presetContent == null || trailContent == null
            || channelPanel == null || palettePanel == null || cardPrefab == null || cardColorStyle == null)
        { Debug.LogError("Craft material customization has incomplete references.", this); enabled = false; return; }
        if (!catalog.IsValid(out string error))
        { Debug.LogError(error, catalog); enabled = false; return; }
        for (int i = 0; i < catalog.materials.Length; i++)
        {
            int index = i;
            var definition = catalog.materials[i];
            var card = Instantiate(cardPrefab, materialContent);
            card.name = "Surface Material - " + definition.id;
            card.transform.localScale = Vector3.one;
            card.SetColorStyle(cardColorStyle);
            card.SetShip(definition.displayName, definition.thumbnail);
            card.SetAvailability(true);
            card.SetInteractable(true);
            card.SetClickAction(() => SelectMaterial(index));
            cards.Add(card);
        }
        if (skinButton != null) skinButton.onClick.AddListener(OpenSkin);
        effectColorButton.onClick.AddListener(OpenMaterials);
        configured = true;
    }

    private void OnEnable()
    {
        if (!configured) return;
        if (cosmetics != null) cosmetics.Changed += Refresh;
        flow.SurfaceChanged += Refresh;
        picker.MaterialEffectColorChanged += ColorChanged;
        Refresh();
    }
    private void OnDisable()
    {
        if (!configured) return;
        if (cosmetics != null) cosmetics.Changed -= Refresh;
        flow.SurfaceChanged -= Refresh;
        picker.MaterialEffectColorChanged -= ColorChanged;
        materialContent.gameObject.SetActive(false);
        palettePanel.gameObject.SetActive(true);
        if (styleScroll.content == materialContent) styleScroll.content = presetContent;
    }
    private void OnDestroy()
    {
        if (!configured) return;
        if (skinButton != null) skinButton.onClick.RemoveListener(OpenSkin);
        effectColorButton.onClick.RemoveListener(OpenMaterials);
    }
    private void OpenSkin()
    {
        flow.ShowColourSelection();
        picker.SelectChannel(lastSkinChannel);
    }
    private void OpenMaterials()
    {
        flow.ShowColourSelection();
        picker.SelectMaterial();
    }
    public void SelectMaterial(int index)
    {
        if (!configured || index < 0 || index >= catalog.materials.Length) return;
        if (cosmetics != null ? !cosmetics.CanEquip(CosmeticType.Material, catalog.materials[index].id) : catalog.materials[index].requiresUnlock) return;
        var settings = flow.SelectedSurface;
        settings.materialId = catalog.materials[index].id;
        flow.SetSurfaceSettings(settings);
    }
    private void ColorChanged(Color color)
    {
        var definition = catalog.Resolve(flow.SelectedSurface);
        if (definition == null || !definition.UsesEffectColor) return;
        var settings = flow.SelectedSurface;
        settings.effectColor = color;
        flow.SetSurfaceSettings(settings);
    }
    private void Refresh()
    {
        var settings = flow.SelectedSurface;
        var selected = catalog.Resolve(settings);
        picker.SetMaterialEffectColor(settings.effectColor);
        if (effectColorImage != null) effectColorImage.color = selected != null && selected.UsesEffectColor
            ? settings.effectColor : new Color(.5f, .5f, .5f, 1);
        for (int i = 0; i < cards.Count; i++) RefreshCard(cards[i], catalog.materials[i].id, catalog.materials[i] == selected);
        // This is also the only entry to the catalog, including when Matte is selected.
        effectColorButton.gameObject.SetActive(true);
        ShowForChannel(picker.SelectedChannel);
    }
    public void ShowForChannel(ShipColorPaletteSelectionController.ColorChannel channel)
    {
        if (!configured) return;
        bool active = channel == ShipColorPaletteSelectionController.ColorChannel.Material;
        materialContent.gameObject.SetActive(active);
        var selected = catalog.Resolve(flow.SelectedSurface);
        palettePanel.gameObject.SetActive(!active || (selected != null && selected.UsesEffectColor));
        if (!active)
        {
            lastSkinChannel = channel;
            patternCustomization?.ShowForChannel(channel);
            return;
        }
        patternCustomization?.ShowForChannel(channel);
        presetContent.gameObject.SetActive(false);
        trailContent.gameObject.SetActive(false);
        if (styleScroll.content != materialContent)
        {
            styleScroll.StopMovement();
            styleScroll.content = materialContent;
            LayoutRebuilder.ForceRebuildLayoutImmediate(materialContent);
            styleScroll.verticalNormalizedPosition = 1;
            styleScroll.horizontalNormalizedPosition = 0;
        }
    }
    private void RefreshCard(CraftUIButton card, string id, bool selected)
    {
        if (cosmetics != null && cosmetics.TryGet(CosmeticType.Material, id, out var item))
            CosmeticPresentation.Apply(card, item, cosmetics.Catalog, cosmetics.IsOwned(item), selected);
        else card.SetSelected(selected);
    }
}

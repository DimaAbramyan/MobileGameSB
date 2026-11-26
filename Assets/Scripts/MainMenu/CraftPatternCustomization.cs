using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public sealed class CraftPatternCustomization : MonoBehaviour
{
    public CraftCreationFlowController flow;
    public ShipColorPaletteSelectionController picker;
    public ShipPatternCatalog catalog;
    public CraftMaterialCustomization materials;
    public Button patternButton;
    public Button patternColorButton;
    public Image patternColorImage;
    public RectTransform patternContent;
    private readonly List<CraftUIButton> cards = new();
    [Zenject.InjectOptional] private CosmeticService cosmetics;
    private bool configured;

    private void Awake()
    {
        if (flow == null || picker == null || catalog == null || materials == null
            || patternColorButton == null || patternContent == null)
        { Debug.LogError("Craft patterns have incomplete references.", this); enabled = false; return; }
        if (!catalog.IsValid(out string error))
        { Debug.LogError(error, catalog); enabled = false; return; }
        for (int i = 0; i < catalog.patterns.Length; i++)
        {
            int index = i;
            var definition = catalog.patterns[i];
            var card = Instantiate(materials.cardPrefab, patternContent);
            card.name = "Pattern - " + definition.id;
            card.transform.localScale = Vector3.one;
            card.SetColorStyle(materials.cardColorStyle);
            card.SetShip(definition.displayName, definition.thumbnail);
            card.SetAvailability(true);
            card.SetInteractable(true);
            card.SetClickAction(() => SelectPattern(index));
            cards.Add(card);
        }
        if (patternButton != null && patternButton != patternColorButton) patternButton.onClick.AddListener(OpenPatterns);
        patternColorButton.onClick.AddListener(OpenPatterns);
        configured = true;
    }
    private void OnEnable()
    {
        if (!configured) return;
        if (cosmetics != null) cosmetics.Changed += Refresh;
        flow.PatternChanged += Refresh;
        picker.PatternColorChanged += ColorChanged;
        Refresh();
    }
    private void OnDisable()
    {
        if (!configured) return;
        if (cosmetics != null) cosmetics.Changed -= Refresh;
        flow.PatternChanged -= Refresh;
        picker.PatternColorChanged -= ColorChanged;
        patternContent.gameObject.SetActive(false);
    }
    private void OnDestroy()
    {
        if (!configured) return;
        if (patternButton != null && patternButton != patternColorButton) patternButton.onClick.RemoveListener(OpenPatterns);
        patternColorButton.onClick.RemoveListener(OpenPatterns);
    }
    private void OpenPatterns() { flow.ShowColourSelection(); picker.SelectPattern(); }
    public void SelectPattern(int index)
    {
        if (!configured || index < 0 || index >= catalog.patterns.Length) return;
        if (cosmetics != null ? !cosmetics.CanEquip(CosmeticType.Paint, catalog.patterns[index].id) : catalog.patterns[index].requiresUnlock) return;
        var settings = flow.SelectedPattern;
        settings.patternId = catalog.patterns[index].id;
        flow.SetPatternSettings(settings);
    }
    private void ColorChanged(Color color)
    {
        if (!catalog.Resolve(flow.SelectedPattern).UsesColor) return;
        var settings = flow.SelectedPattern; settings.color = color;
        flow.SetPatternSettings(settings);
    }
    private void Refresh()
    {
        var settings = flow.SelectedPattern;
        var selected = catalog.Resolve(settings);
        picker.SetPatternColor(settings.color);
        if (patternColorImage != null) patternColorImage.color = settings.color;
        // The category remains reachable when None is selected; only its palette is hidden.
        patternColorButton.gameObject.SetActive(true);
        for (int i = 0; i < cards.Count; i++) RefreshCard(cards[i], catalog.patterns[i].id, catalog.patterns[i] == selected);
        ShowForChannel(picker.SelectedChannel);
    }
    public void ShowForChannel(ShipColorPaletteSelectionController.ColorChannel channel)
    {
        if (!configured) return;
        bool active = channel == ShipColorPaletteSelectionController.ColorChannel.Pattern;
        patternContent.gameObject.SetActive(active);
        if (!active) return;
        materials.presetContent.gameObject.SetActive(false);
        materials.trailContent.gameObject.SetActive(false);
        materials.materialContent.gameObject.SetActive(false);
        materials.palettePanel.gameObject.SetActive(catalog.Resolve(flow.SelectedPattern).UsesColor);
        if (materials.styleScroll.content != patternContent)
        {
            materials.styleScroll.StopMovement();
            materials.styleScroll.content = patternContent;
            LayoutRebuilder.ForceRebuildLayoutImmediate(patternContent);
            materials.styleScroll.verticalNormalizedPosition = 1;
        }
    }
    private void RefreshCard(CraftUIButton card, string id, bool selected)
    {
        if (cosmetics != null && cosmetics.TryGet(CosmeticType.Paint, id, out var item))
            CosmeticPresentation.Apply(card, item, cosmetics.Catalog, cosmetics.IsOwned(item), selected);
        else card.SetSelected(selected);
    }
}

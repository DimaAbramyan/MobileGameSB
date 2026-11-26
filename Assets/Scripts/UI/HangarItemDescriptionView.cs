using TMPro;
using UnityEngine;
using UnityEngine.Localization;

/// <summary>Shared rendering for both item types; no stat formulas or progression mutations.</summary>
public sealed class HangarItemDescriptionView : MonoBehaviour
{
    [SerializeField] private StatBlocksView generalStats, passiveStats, activeStats;
    [SerializeField] private StatDescriptionView weaponDescription, passiveDescription, activeDescription;
    [SerializeField] private GameObject passiveSection, activeSection;
    [SerializeField] private TMP_Text title, levelText, rarityText;
    [SerializeField] private TMP_Text typeText, activeAbilityNameText, passiveAbilityNameText, effectNameText;
    [SerializeField] private StatBlocksView overviewStats;
    [SerializeField] private UnityEngine.UI.Image icon;
    private LocalizedString titleString, levelString, rarityString;
    private LocalizedString typeString, activeNameString, passiveNameString, effectNameString;
    public CraftContentDefinition Content { get; private set; }
    public int Level { get; private set; }
    public StatBlocksView GeneralStats => generalStats;
    public StatBlocksView OverviewStats => overviewStats;
    public Sprite DisplayedPortrait => icon != null ? icon.sprite : null;

    public static ScriptableObject MetaFor(CraftContentDefinition content) => content is HullContentDefinition hull
        ? hull.Data?.ShipMetaConfig : content is WeaponContentDefinition weapon ? weapon.Data?.WeaponMetaConfig : null;

    public void Bind(CraftContentDefinition content, int level, IStatValueResolver resolver = null)
    {
        Content = content; Level = level;
        var meta = MetaFor(content);
        bool overrideFallback = isSummary && StatPresentation.Summary(meta)?.overrideExisting == true;
        BindStats(generalStats, meta, level, resolver);
        BindStats(overviewStats, meta, level, resolver);
        BindStats(passiveStats, meta, level, resolver);
        BindStats(activeStats, meta, level, resolver);
        weaponDescription?.SetFallback(!overrideFallback && content is WeaponContentDefinition
            ? !string.IsNullOrWhiteSpace(content.ActiveAbilityDescription) ? content.ActiveAbilityDescription : content.PassiveAbilityDescription : "");
        passiveDescription?.SetFallback(overrideFallback ? "" : content?.PassiveAbilityDescription);
        activeDescription?.SetFallback(overrideFallback ? "" : content?.ActiveAbilityDescription);
        SetSection(passiveSection, passiveStats, StatPresentation.Description(meta, StatDescriptionKind.PassiveAbility, IsSummary), content?.PassiveAbilityDescription);
        SetSection(activeSection, activeStats, StatPresentation.Description(meta, StatDescriptionKind.ActiveAbility, IsSummary), content?.ActiveAbilityDescription);
        if (icon != null) { icon.sprite = isSummary ? content?.Icon : StatPresentation.Portrait(content); icon.enabled = icon.sprite != null; }
        Unsubscribe();
        if (title != null)
        {
            title.text = content?.DisplayName ?? "";
            titleString = meta is ShipMetaConfig ship ? ship.LocalizedDisplayName : (meta as WeaponMetaConfig)?.LocalizedDisplayName;
            if (titleString != null && !titleString.IsEmpty) titleString.StringChanged += SetTitle;
        }
        if (levelText != null)
        {
            levelString = new LocalizedString("UI", "hangar.details.level") { Arguments = new object[] { level, content?.MaxUpgradeLevel ?? 0 } };
            levelString.StringChanged += SetLevel;
        }
        if (rarityText != null && content != null)
        {
            rarityString = new LocalizedString("UI", "fragments.rarity." + content.Rarity);
            rarityString.StringChanged += SetRarity;
        }
        if (!isSummary) BindDetailedLabels(meta, content);
    }
    private void BindDetailedLabels(ScriptableObject meta, CraftContentDefinition content)
    {
        if (typeText != null)
        {
            typeString = new LocalizedString("UI", content is HullContentDefinition ? "hangar.details.type.ship" : "hangar.details.type.weapon");
            typeString.StringChanged += SetType;
        }
        if (activeAbilityNameText != null)
        {
            activeNameString = (meta as ShipMetaConfig)?.DetailedActiveAbilityName;
            if (activeNameString == null || activeNameString.IsEmpty) activeNameString = AbilityFallback("active", content);
            activeNameString.StringChanged += SetActiveName;
        }
        if (passiveAbilityNameText != null)
        {
            passiveNameString = (meta as ShipMetaConfig)?.DetailedPassiveAbilityName;
            if (passiveNameString == null || passiveNameString.IsEmpty) passiveNameString = AbilityFallback("passive", content);
            passiveNameString.StringChanged += SetPassiveName;
        }
        if (effectNameText != null)
        {
            effectNameText.text = content?.DisplayName ?? "";
            effectNameString = (meta as WeaponMetaConfig)?.DetailedEffectName;
            if (effectNameString == null || effectNameString.IsEmpty) effectNameString = (meta as WeaponMetaConfig)?.LocalizedDisplayName;
            if (effectNameString != null && !effectNameString.IsEmpty) effectNameString.StringChanged += SetEffectName;
        }
    }
    private static LocalizedString AbilityFallback(string kind, CraftContentDefinition content) =>
        new LocalizedString("UI", "hangar.details." + kind + "Fallback") { Arguments = new object[] { content?.DisplayName ?? "" } };
    [SerializeField] private bool isSummary;
    public bool IsSummary => isSummary;
    private static void BindStats(StatBlocksView view, ScriptableObject meta, int level, IStatValueResolver resolver)
    {
        if (view == null) return;
        view.Preview(meta, level);
        if (resolver != null) view.Show(meta, resolver);
    }
    private static void SetSection(GameObject section, StatBlocksView stats, StatDescriptionSettings description, string fallback)
    {
        if (section == null) return;
        bool hasText = description != null && (!string.IsNullOrEmpty(description.text) || description.localizedText != null && !description.localizedText.IsEmpty);
        section.SetActive(stats != null && stats.CellCount > 0 || hasText || !string.IsNullOrEmpty(fallback));
    }
    private void SetTitle(string value) { if (title != null) title.text = value; }
    private void SetLevel(string value) { if (levelText != null) levelText.text = value; }
    private void SetRarity(string value) { if (rarityText != null) rarityText.text = value; }
    private void SetType(string value) { if (typeText != null) typeText.text = value; }
    private void SetActiveName(string value) { if (activeAbilityNameText != null) activeAbilityNameText.text = value; }
    private void SetPassiveName(string value) { if (passiveAbilityNameText != null) passiveAbilityNameText.text = value; }
    private void SetEffectName(string value) { if (effectNameText != null) effectNameText.text = value; }
    private void OnDisable() => Unsubscribe();
    private void Unsubscribe()
    {
        if (titleString != null && !titleString.IsEmpty) titleString.StringChanged -= SetTitle;
        if (levelString != null) levelString.StringChanged -= SetLevel;
        if (rarityString != null) rarityString.StringChanged -= SetRarity;
        if (typeString != null) typeString.StringChanged -= SetType;
        if (activeNameString != null) activeNameString.StringChanged -= SetActiveName;
        if (passiveNameString != null) passiveNameString.StringChanged -= SetPassiveName;
        if (effectNameString != null && !effectNameString.IsEmpty) effectNameString.StringChanged -= SetEffectName;
        titleString = levelString = rarityString = null;
        typeString = activeNameString = passiveNameString = effectNameString = null;
    }
}

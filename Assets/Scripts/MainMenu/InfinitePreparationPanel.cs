using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

public sealed class InfinitePreparationPanel : MonoBehaviour
{
    [SerializeField] private Button backButton, startButton;
    [SerializeField] private Button[] difficultyButtons;
    [SerializeField] private TMP_Text[] difficultyLabels;
    [SerializeField] private TMP_Text title, subtitle, backLabel, difficultyHeading, profileTitle, description,
        growth, rewardHeading, rewardText, multiplier, entryCaption, cost, startLabel, status;
    private InfiniteModeLauncher launcher;
    private NewMainMenuTabsController navigation;
    private InfiniteDifficultyProfile selected;
    private UnityEngine.Events.UnityAction[] handlers;
    private string error;
    public InfiniteDifficultyProfile SelectedProfile => selected;
    public string DisplayedCost => cost.text;
    public void Open(InfiniteModeLauncher source, NewMainMenuTabsController tabs)
    {
        launcher = source; navigation = tabs;
        if (launcher.Configuration == null) { Debug.LogError("Infinite preparation configuration is missing.", this); return; }
        selected ??= launcher.Configuration.difficulty; // Hard on the first open; preserve later choices.
        error = null;
        navigation.OpenAdditionalWindow(gameObject);
        Refresh();
    }
    private void Awake()
    {
        backButton.onClick.AddListener(Close);
        startButton.onClick.AddListener(StartSelected);
        handlers = new UnityEngine.Events.UnityAction[difficultyButtons.Length];
        for (int i = 0; i < handlers.Length; i++)
        { int index = i; handlers[i] = () => SelectDifficulty(index); difficultyButtons[i].onClick.AddListener(handlers[i]); }
    }
    private void OnEnable() { LocalizationSettings.SelectedLocaleChanged += LocaleChanged; }
    private void OnDisable() { LocalizationSettings.SelectedLocaleChanged -= LocaleChanged; }
    private void OnDestroy()
    {
        backButton.onClick.RemoveListener(Close); startButton.onClick.RemoveListener(StartSelected);
        if (handlers != null) for (int i = 0; i < handlers.Length; i++) difficultyButtons[i].onClick.RemoveListener(handlers[i]);
    }
    private void LocaleChanged(Locale _) => Refresh();
    public static string Text(string key) => new LocalizedString("UI", key).GetLocalizedString();
    private static string ProfileText(LocalizedString value, string fallback) => value == null || value.IsEmpty ? fallback : value.GetLocalizedString();
    public void SelectDifficulty(int index)
    {
        if (launcher == null || launcher.IsLoading) return;
        var choices = launcher.Configuration.preparationProfiles;
        if (index < 0 || index >= choices.Length || choices[index] == null) return;
        selected = choices[index]; error = null; Refresh();
    }
    public void Close() { if (launcher == null || !launcher.IsLoading) navigation?.GoToPreviousWindow(); }
    public void StartSelected()
    {
        if (launcher == null || launcher.IsLoading || selected == null) return;
        startButton.interactable = false;
        if (!launcher.StartPrepared(selected, out error)) Refresh();
    }
    private void Refresh()
    {
        if (launcher == null || selected == null) return;
        title.text = "INFINITE"; subtitle.text = Text("infinite.subtitle"); backLabel.text = Text("infinite.back");
        difficultyHeading.text = Text("infinite.difficulty");
        profileTitle.text = ProfileText(selected.displayName, selected.name);
        description.text = ProfileText(selected.description, "");
        growth.text = ProfileText(selected.growthDescription, "") + "\n"
            + string.Format(Text("infinite.threat"), selected.initialThreatBudget, selected.threatGrowthPerLevel);
        rewardHeading.text = Text("infinite.possibleRewards");
        rewardText.text = Text("infinite.metalReward");
        multiplier.text = string.Format(Text("infinite.multiplierPlanned"), selected.plannedRewardMultiplier);
        entryCaption.text = Text("infinite.entryCost"); cost.text = selected.entryMetalCost.ToString();
        startLabel.text = Text("infinite.start");
        status.text = string.IsNullOrEmpty(error) ? "" : error.StartsWith("infinite.") || error.StartsWith("runRecovery.") ? Text(error) : error;
        startButton.interactable = !launcher.IsLoading;
        var choices = launcher.Configuration.preparationProfiles;
        for (int i = 0; i < difficultyButtons.Length; i++)
        {
            bool available = i < choices.Length && choices[i] != null;
            difficultyButtons[i].gameObject.SetActive(available);
            if (!available) continue;
            difficultyLabels[i].text = ProfileText(choices[i].displayName, choices[i].name);
            bool chosen = choices[i] == selected;
            difficultyButtons[i].image.color = chosen ? new Color(.13f,.43f,.66f) : new Color(.09f,.14f,.22f);
            difficultyLabels[i].fontStyle = chosen ? FontStyles.Bold : FontStyles.Normal;
        }
    }
}

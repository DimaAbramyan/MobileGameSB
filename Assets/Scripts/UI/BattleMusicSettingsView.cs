using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.UI;

// Built inside the existing Audio panel; its options and credits always come from the catalog.
public sealed class BattleMusicSettingsView : MonoBehaviour
{
    private AudioVolumeService audioService;
    private TMP_Dropdown dropdown;
    private TMP_Text credits, status;
    private Button creditsButton;
    private readonly LocalizedString titleString = new(BattleMusicTableProvider.TableName, "audio.battle_music");
    private readonly LocalizedString creditsString = new(BattleMusicTableProvider.TableName, "audio.music_credits");
    private readonly LocalizedString unavailableString = new(BattleMusicTableProvider.TableName, "audio.music_unavailable");
    private bool subscribed;
    private bool showingUnavailable;
    private LocalizedString.ChangeHandler titleChanged, creditsChanged;

    public static BattleMusicSettingsView Create(RectTransform panel, AudioVolumeService service, TMP_Text style)
    {
        var existing = panel.GetComponentInChildren<BattleMusicSettingsView>(true);
        if (existing != null) return existing;
        var host = new GameObject("BattleMusic", typeof(RectTransform));
        var rect = (RectTransform)host.transform; rect.SetParent(panel, false);
        rect.anchorMin = new Vector2(.02f, 0f); rect.anchorMax = new Vector2(.98f, 0f);
        rect.pivot = new Vector2(.5f, 1f); rect.anchoredPosition = new Vector2(0f, -8f); rect.sizeDelta = new Vector2(0f, 150f);
        var background = host.AddComponent<Image>(); background.color = new Color(.06f, .09f, .14f, .94f); background.raycastTarget = false;
        var view = host.AddComponent<BattleMusicSettingsView>();
        view.Build(service, style);
        return view;
    }
    private TMP_Text Text(string name, RectTransform parent, TMP_Text style, float y, float height)
    {
        var host = new GameObject(name, typeof(RectTransform)); host.transform.SetParent(parent, false);
        var text = host.AddComponent<TextMeshProUGUI>();
        text.font = style != null ? style.font : TMP_Settings.defaultFontAsset;
        text.fontSize = style != null ? Mathf.Clamp(style.fontSize, 18f, 28f) : 24f;
        text.color = style != null ? style.color : Color.white; text.richText = false;
        text.raycastTarget = false; text.textWrappingMode = TextWrappingModes.Normal;
        var rect = text.rectTransform; rect.anchorMin = new Vector2(0, 1); rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(.5f, 1); rect.anchoredPosition = new Vector2(0, y); rect.sizeDelta = new Vector2(0, height);
        return text;
    }
    private void Build(AudioVolumeService service, TMP_Text style)
    {
        audioService = service;
        var root = (RectTransform)transform;
        var label = Text("Label", root, style, 0f, 32f);
        titleChanged = value => label.text = value;
        titleString.StringChanged += titleChanged;
        var dropdownHost = TMP_DefaultControls.CreateDropdown(new TMP_DefaultControls.Resources());
        dropdownHost.name = "Track"; dropdownHost.transform.SetParent(root, false);
        var dropRect = (RectTransform)dropdownHost.transform;
        dropRect.anchorMin = new Vector2(0, 1); dropRect.anchorMax = Vector2.one; dropRect.pivot = new Vector2(.5f, 1);
        dropRect.anchoredPosition = new Vector2(0, -36f); dropRect.sizeDelta = new Vector2(0, 62f);
        dropdown = dropdownHost.GetComponent<TMP_Dropdown>();
        dropdownHost.GetComponent<Image>().color = new Color(.12f, .17f, .24f, .95f);
        foreach (var text in dropdownHost.GetComponentsInChildren<TMP_Text>(true))
        { text.font = label.font; text.fontSize = 20f; text.color = Color.white; text.richText = false; text.textWrappingMode = TextWrappingModes.Normal; }
        dropdown.template.GetComponent<Image>().color = new Color(.08f, .12f, .18f, 1f);
        var item = dropdown.template.GetComponentInChildren<Toggle>(true);
        if (item != null)
        {
            ((RectTransform)item.transform).sizeDelta = new Vector2(0, 62f);
            if (item.targetGraphic != null) item.targetGraphic.color = Color.white;
            var colors = item.colors;
            colors.normalColor = new Color(.12f, .17f, .24f);
            colors.highlightedColor = new Color(.20f, .32f, .46f);
            colors.selectedColor = new Color(.16f, .36f, .56f);
            colors.pressedColor = new Color(.10f, .25f, .40f);
            item.colors = colors;
        }
        dropdown.template.sizeDelta = new Vector2(0, 280f);
        var buttonHost = new GameObject("Music Credits", typeof(RectTransform), typeof(Image), typeof(Button));
        var buttonRect = (RectTransform)buttonHost.transform; buttonRect.SetParent(root, false);
        buttonRect.anchorMin = new Vector2(0, 1); buttonRect.anchorMax = Vector2.one;
        buttonRect.pivot = new Vector2(.5f, 1); buttonRect.anchoredPosition = new Vector2(0, -104f); buttonRect.sizeDelta = new Vector2(0, 44f);
        buttonHost.GetComponent<Image>().color = new Color(.12f, .17f, .24f, .95f);
        creditsButton = buttonHost.GetComponent<Button>();
        var creditLabel = Text("Label", buttonRect, style, -2f, 40f); creditLabel.alignment = TextAlignmentOptions.Center;
        creditsChanged = value => creditLabel.text = value;
        creditsString.StringChanged += creditsChanged;
        // Credits are an inline, scrollable foldout in Audio, not a separate settings screen.
        var scrollHost = new GameObject("Attribution", typeof(RectTransform), typeof(Image), typeof(ScrollRect));
        var scrollRect = (RectTransform)scrollHost.transform; scrollRect.SetParent(root, false);
        scrollRect.anchorMin = new Vector2(0, 1); scrollRect.anchorMax = Vector2.one;
        scrollRect.pivot = new Vector2(.5f, 1); scrollRect.anchoredPosition = new Vector2(0, -152f); scrollRect.sizeDelta = new Vector2(0, 220f);
        scrollHost.GetComponent<Image>().color = new Color(.05f, .08f, .13f, .98f);
        var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D));
        var viewportRect = (RectTransform)viewport.transform; viewportRect.SetParent(scrollRect, false);
        viewportRect.anchorMin = Vector2.zero; viewportRect.anchorMax = Vector2.one; viewportRect.offsetMin = new Vector2(10, 10); viewportRect.offsetMax = new Vector2(-10, -10);
        credits = Text("Credits", viewportRect, style, 0, 0); credits.fontSize = 18;
        credits.alignment = TextAlignmentOptions.TopLeft;
        credits.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        var scroll = scrollHost.GetComponent<ScrollRect>(); scroll.viewport = viewportRect; scroll.content = credits.rectTransform; scroll.horizontal = false;
        creditsButton.onClick.AddListener(() => scrollHost.SetActive(!scrollHost.activeSelf));
        scrollHost.SetActive(false);
        status = Text("Status", root, style, -152f, 52f); status.fontSize = 18f;
        unavailableString.StringChanged += ShowUnavailable;
        dropdown.onValueChanged.AddListener(Select);
        Subscribe(); Refresh();
    }
    private void Select(int index)
    {
        var tracks = audioService.BattleMusicCatalog.Tracks;
        if (index < 0 || index >= tracks.Count) return;
        if (!audioService.SelectBattleTrack(tracks[index].id, out string reason))
        { Debug.LogWarning(reason, this); showingUnavailable = true; unavailableString.RefreshString(); }
        else { showingUnavailable = false; status.text = string.Empty; }
        Refresh();
    }
    private void ShowUnavailable(string value) { if (showingUnavailable) status.text = value; }
    private void Refresh()
    {
        if (audioService?.BattleMusicCatalog == null || dropdown == null) return;
        if (audioService.HasBattleMusicError) { showingUnavailable = true; unavailableString.RefreshString(); }
        dropdown.options.Clear();
        var text = new StringBuilder(); int selected = 0;
        var tracks = audioService.BattleMusicCatalog.Tracks;
        for (int i = 0; i < tracks.Count; i++)
        {
            var track = tracks[i]; bool active = track.id == audioService.SelectedBattleTrackId;
            if (active) selected = i;
            dropdown.options.Add(new TMP_Dropdown.OptionData((active ? "✓ " : "") + track.title + "\n" + track.author));
            if (text.Length > 0) text.Append("\n\n");
            text.Append(track.attribution);
        }
        dropdown.SetValueWithoutNotify(selected); dropdown.RefreshShownValue(); credits.text = text.ToString();
    }
    private void Subscribe()
    {
        if (audioService == null || subscribed) return;
        audioService.BattleMusicChanged += Refresh; subscribed = true;
    }
    private void OnEnable() { Subscribe(); Refresh(); }
    private void OnDisable()
    {
        if (subscribed) audioService.BattleMusicChanged -= Refresh;
        subscribed = false;
        if (dropdown != null) dropdown.Hide();
    }
    private void OnDestroy()
    {
        if (titleChanged != null) titleString.StringChanged -= titleChanged;
        if (creditsChanged != null) creditsString.StringChanged -= creditsChanged;
        unavailableString.StringChanged -= ShowUnavailable;
    }
}

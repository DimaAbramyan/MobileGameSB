using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.UI;

public sealed class InfiniteEventView : MonoBehaviour
{
    [SerializeField] private Image illustration;
    [SerializeField] private TMP_Text description;
    [SerializeField] private ScrollRect descriptionScroll;
    [SerializeField] private GridLayoutGroup choices;
    [SerializeField] private Button choicePrefab;
    private readonly List<Button> buttons = new();
    private readonly List<(LocalizedString text, LocalizedString.ChangeHandler callback)> bindings = new();
    private RectTransform panel;
    private RectTransform viewport;
    private int selection = -1;
    private bool acceptingChoice;
    private float originalCellHeight;
    private string titleText, descriptionText, unavailableReason;

    private void Awake()
    {
        originalCellHeight = choices.cellSize.y;
        foreach (Transform child in choices.transform)
            if (child.TryGetComponent<Button>(out _)) child.gameObject.SetActive(false);
    }

    internal bool IsConfigured => illustration != null && description != null && descriptionScroll != null
        && choices != null && choicePrefab != null && choicePrefab.GetComponentInChildren<TMP_Text>(true) != null;

    internal void Show(InfiniteEventStage stage, LocalizedString title = null)
    {
        ClearBindings();
        foreach (var button in buttons)
        {
            button.gameObject.SetActive(false);
            Destroy(button.gameObject);
        }
        buttons.Clear();
        selection = -1;
        acceptingChoice = true;
        unavailableReason = null;
        titleText = descriptionText = string.Empty;
        illustration.sprite = stage.image;
        illustration.enabled = stage.image != null;
        illustration.preserveAspect = true;
        if (title != null && !title.IsEmpty) Bind(title, UpdateTitle);
        RefreshDescription();
        Bind(stage.description, value => { descriptionText = value; RefreshDescription(); });
        for (int i = 0; i < stage.choices.Length; i++)
        {
            var button = Instantiate(choicePrefab, choices.transform);
            buttons.Add(button);
            var label = button.GetComponentInChildren<TMP_Text>();
            label.text = string.Empty;
            Bind(stage.choices[i].label, value => label.text = value);
            int index = i;
            button.onClick.AddListener(() =>
            {
                if (!acceptingChoice) return;
                selection = index;
                SetInteractable(false);
            });
        }
        var cell = choices.cellSize;
        var rect = (RectTransform)choices.transform;
        cell.y = Mathf.Min(originalCellHeight, Mathf.Max(1f,
            (rect.rect.height - choices.padding.vertical - choices.spacing.y * (buttons.Count - 1)) / buttons.Count));
        choices.cellSize = new Vector2(cell.x, cell.y);
    }

    private void Bind(LocalizedString text, LocalizedString.ChangeHandler callback)
    {
        bindings.Add((text, callback));
        text.StringChanged += callback;
    }

    private void UpdateTitle(string value)
    {
        titleText = value;
        RefreshDescription();
    }

    internal int TakeSelection()
    {
        int value = selection;
        selection = -1;
        return value;
    }

    internal void ShowUnavailable(string reason)
    {
        unavailableReason = RunBuffLocale.IsRussian ? "Действие сейчас недоступно." : reason;
        RefreshDescription();
        SetInteractable(true);
    }

    private void RefreshDescription()
    {
        string text = string.IsNullOrEmpty(titleText) ? descriptionText : titleText + "\n\n" + descriptionText;
        description.text = string.IsNullOrEmpty(unavailableReason) ? text : text + "\n\n" + unavailableReason;
        description.ForceMeshUpdate();
        descriptionScroll.content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,
            Mathf.Max(descriptionScroll.viewport.rect.height, description.preferredHeight));
        descriptionScroll.verticalNormalizedPosition = 1f;
    }

    private void SetInteractable(bool value)
    {
        acceptingChoice = value;
        foreach (var button in buttons) button.interactable = value;
    }

    private void LateUpdate()
    {
        if (panel == null)
        {
            panel = (RectTransform)transform;
            viewport = (RectTransform)transform.parent;
        }
        var size = panel.rect.size;
        var available = viewport.rect.size;
        if (size.x <= 0f || size.y <= 0f) return;
        panel.localScale = Vector3.one * Mathf.Min(available.x / size.x, available.y / size.y);
    }

    private void ClearBindings()
    {
        foreach (var (text, callback) in bindings) text.StringChanged -= callback;
        bindings.Clear();
    }

    private void OnDestroy() => ClearBindings();
}

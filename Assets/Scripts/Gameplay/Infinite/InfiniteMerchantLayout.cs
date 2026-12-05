using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Default portrait layout. The authored prefabs expose these same references.
public static class InfiniteMerchantLayout
{
    private static readonly Color Background = new(.04f, .06f, .1f, 1f);
    private static readonly Color Panel = new(.10f, .14f, .21f, 1f);
    private static readonly Color Accent = new(.25f, .33f, .48f, 1f);

    public static InfiniteMerchantView Create(Transform parent)
    {
        var root = Rect("Infinite Merchant", parent);
        Stretch(root);
        AddImage(root, Background);
        var view = root.gameObject.AddComponent<InfiniteMerchantView>();
        var safe = Rect("Safe area", root);
        Stretch(safe);
        safe.gameObject.AddComponent<SafeArea>().IncludeBottomInset();
        var body = Rect("Portrait layout", safe);
        Stretch(body);
        body.offsetMin = new Vector2(18, 12);
        body.offsetMax = new Vector2(-18, -12);
        Vertical(body, 8);
        view.heading = Label("Title", body, 34);
        view.heading.fontStyle = FontStyles.Bold;
        view.balance = Label("Metal", body, 28);
        view.ships = Label("Ship summary", body, 21);
        var tabs = Rect("Tabs", body);
        var tabLayout = tabs.gameObject.AddComponent<HorizontalLayoutGroup>();
        tabLayout.spacing = 6;
        tabLayout.childControlWidth = tabLayout.childControlHeight = true;
        tabLayout.childForceExpandWidth = tabLayout.childForceExpandHeight = true;
        Size(tabs, 56);
        view.tabs = new Button[3];
        view.tabLabels = new TMP_Text[3];
        for (int i = 0; i < 3; i++)
            view.tabs[i] = Button("Tab " + (i + 1), tabs, out view.tabLabels[i], 20);
        var area = Rect("Vertical scroll", body);
        Size(area, 20, flexible: 1);
        view.scroll = area.gameObject.AddComponent<ScrollRect>();
        view.scroll.horizontal = false;
        view.scroll.vertical = true;
        view.scroll.movementType = ScrollRect.MovementType.Clamped;
        var viewport = Rect("Viewport", area);
        Stretch(viewport);
        AddImage(viewport, Color.clear);
        viewport.gameObject.AddComponent<RectMask2D>();
        view.scroll.viewport = viewport;
        var content = Rect("Cards", viewport);
        content.anchorMin = new Vector2(0, 1);
        content.anchorMax = content.pivot = Vector2.one;
        content.anchoredPosition = Vector2.zero;
        content.sizeDelta = Vector2.zero;
        Vertical(content, 8);
        var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        view.scroll.content = content;
        view.status = Label("Status", body, 20);
        view.footer = Button("Continue", body, out view.footerLabel);
        view.modal = Rect("Confirmation", safe);
        Stretch(view.modal);
        AddImage(view.modal, new Color(0, 0, 0, .85f));
        var confirmation = Rect("Confirmation panel", view.modal);
        confirmation.anchorMin = new Vector2(.08f, .5f);
        confirmation.anchorMax = new Vector2(.92f, .5f);
        confirmation.pivot = new Vector2(.5f, .5f);
        confirmation.sizeDelta = Vector2.zero;
        AddImage(confirmation, Panel);
        Vertical(confirmation, 10, 14);
        confirmation.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        view.modalDetails = Label("Summary", confirmation, 26);
        view.modalAccept = Button("Confirm", confirmation, out view.modalAcceptLabel);
        view.modalCancel = Button("Cancel", confirmation, out view.modalCancelLabel);
        view.modal.gameObject.SetActive(false);
        return view;
    }

    public static InfiniteMerchantCardView CreateCard(Transform parent, bool product)
    {
        var root = Rect(product ? "Merchant product card" : "Merchant service card", parent);
        AddImage(root, Panel).raycastTarget = false;
        Vertical(root, 5, 10);
        var card = root.gameObject.AddComponent<InfiniteMerchantCardView>();
        var header = Rect("Header", root);
        var row = header.gameObject.AddComponent<HorizontalLayoutGroup>();
        row.spacing = 8;
        row.childControlWidth = row.childControlHeight = true;
        row.childForceExpandWidth = row.childForceExpandHeight = false;
        row.childAlignment = TextAnchor.MiddleLeft;
        var icon = Rect("Icon", header);
        var iconSize = Size(icon, 44);
        iconSize.minWidth = iconSize.preferredWidth = 44;
        card.icon = AddImage(icon, Color.white);
        card.icon.preserveAspect = true;
        card.icon.raycastTarget = false;
        card.heading = Label("Name", header, 25);
        card.heading.alignment = TextAlignmentOptions.MidlineLeft;
        card.heading.fontStyle = FontStyles.Bold;
        card.heading.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
        card.details = Label("Details", root, 21);
        card.details.alignment = TextAlignmentOptions.TopLeft;
        card.action = Button("Action", root, out card.actionLabel);
        return card;
    }

    private static RectTransform Rect(string name, Transform parent)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        if (parent != null) rect.SetParent(parent, false);
        return rect;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    private static Image AddImage(RectTransform rect, Color color)
    {
        var image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        return image;
    }

    private static TMP_Text Label(string name, Transform parent, int size)
    {
        var label = Rect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
        label.fontSize = size;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        label.richText = false;
        return label;
    }

    private static Button Button(string name, Transform parent, out TMP_Text label, int size = 23)
    {
        var rect = Rect(name, parent);
        var image = AddImage(rect, Accent);
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        Size(rect, 56);
        var group = Vertical(rect, 0, 5);
        group.childAlignment = TextAnchor.MiddleCenter;
        label = Label("Label", rect, size);
        return button;
    }

    private static VerticalLayoutGroup Vertical(RectTransform rect, int spacing, int padding = 0)
    {
        var layout = rect.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(padding, padding, padding, padding);
        layout.spacing = spacing;
        layout.childControlHeight = layout.childControlWidth = true;
        layout.childForceExpandHeight = false;
        layout.childForceExpandWidth = true;
        return layout;
    }

    private static LayoutElement Size(RectTransform rect, int minHeight, int flexible = 0)
    {
        var size = rect.gameObject.AddComponent<LayoutElement>();
        size.minHeight = minHeight;
        size.flexibleHeight = flexible;
        return size;
    }
}

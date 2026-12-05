using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[Serializable]
public sealed class InfiniteMapRouteStyle
{
    public Color battleColor = new(.85f, .22f, .22f);
    public Color anomalyColor = new(.66f, .30f, .88f);
    public Color eventColor = new(.20f, .46f, .90f);
    public Color merchantColor = new(1f, .79f, .22f);
    public Color portalColor = new(.46f, .26f, .76f);
    public Vector2 nodeSize = new(82f, 56f);
    public Vector2 nodeSpacing = new(118f, 140f);
    [Min(1f)] public float connectionThickness = 3f;
    public Color connectionColor = new(.56f, .60f, .68f);
}

// Reused by the opening menu and the route between battles.
internal sealed class InfiniteMapRouteView : IDisposable
{

    private readonly GameObject root;
    private readonly InfiniteMapGraph graph;
    private readonly GameObject map;
    private InfiniteEventView eventView;
    private InfiniteMerchantView merchantView;
    private readonly Color merchantColor;
    private readonly Color portalColor;
    private GameObject portalPanel, portalCancel;
    private TMP_Text portalStatus;
    private bool portalDestinations;
    internal enum PortalAction { None, Activate, Continue, Cancel, Confirm }
    private PortalAction portalAction;
    private readonly RectTransform content;
    private readonly TMP_Text status;
    private readonly Button[] buttons;
    private int selection = -1;
    private Action<int> openingSelection;
    internal GameObject Window => root;
    private readonly bool previewOffRoute;

    public InfiniteMapRouteView(Transform parent, InfiniteMapGraph graph, InfiniteMapRouteStyle style, bool previewOffRoute)
        : this(parent, graph, style, previewOffRoute, embedded: false) { }

    internal InfiniteMapRouteView(Transform parent, InfiniteMapGraph graph, InfiniteMapRouteStyle style, bool previewOffRoute, bool embedded)
    {
        this.graph = graph;
        this.previewOffRoute = previewOffRoute;
        style ??= new InfiniteMapRouteStyle();
        merchantColor = style.merchantColor;
        portalColor = style.portalColor;
        Vector2 size = Vector2.Max(Vector2.one, style.nodeSize);
        Vector2 spacing = Vector2.Max(size + Vector2.one, style.nodeSpacing);
        Vector2 padding = size * .5f + new Vector2(16f, 16f);
        root = new GameObject("Infinite sector route", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
        root.transform.SetParent(parent, false);
        var canvas = root.GetComponent<Canvas>();
        canvas.sortingOrder = 100;
        if (embedded)
        {
            Stretch((RectTransform)root.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            canvas.overrideSorting = true;
        }
        else
        {
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(720f, 1280f);
            scaler.matchWidthOrHeight = .35f;
        }

        var background = Image("Backdrop", root.transform, new Color(.04f, .06f, .1f, .99f));
        map = background.gameObject;
        Stretch(background.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        status = Label("Route status", background.transform, "", 22f);
        Stretch(status.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(16f, 8f), new Vector2(-16f, 48f));

        var viewport = Rect("Route viewport", background.transform);
        Stretch(viewport, Vector2.zero, Vector2.one, new Vector2(16f, 52f), new Vector2(-16f, -16f));
        viewport.gameObject.AddComponent<RectMask2D>();
        // An invisible graphic makes the whole viewport scrollable.
        viewport.gameObject.AddComponent<Image>().color = Color.clear;
        var scroll = viewport.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = viewport;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Elastic;
        scroll.inertia = true;
        Canvas.ForceUpdateCanvases();
        content = Rect("Route", viewport);
        content.anchorMin = content.anchorMax = content.pivot = new Vector2(.5f, 0f);
        int firstLane = 31, lastLane = 0;
        foreach (var node in graph.nodes)
        {
            firstLane = Mathf.Min(firstLane, node.position);
            lastLane = Mathf.Max(lastLane, node.position);
        }
        float width = padding.x * 2f + (lastLane - firstLane) * spacing.x;
        if (viewport.rect.width > 0f && width > viewport.rect.width)
        {
            float fit = viewport.rect.width / width;
            size.x *= fit;
            spacing.x *= fit;
            padding.x *= fit;
            width = viewport.rect.width;
        }
        // Keep long routes scrollable even on tall screens, with about five layers visible at once.
        spacing.y = Mathf.Max(spacing.y, viewport.rect.height / 5f);
        content.sizeDelta = new Vector2(width, padding.y * 2f + (graph.layerCount - 1) * spacing.y);
        scroll.content = content;
        Vector2 Position(InfiniteMapNode node) => new(padding.x + (node.position - firstLane) * spacing.x,
            padding.y + node.layer * spacing.y);

        foreach (var node in graph.nodes)
        foreach (int target in node.outgoingIds)
        {
            Vector2 start = Position(node);
            Vector2 delta = Position(graph.nodes[target]) - start;
            var edge = Image("Route connection", content, style.connectionColor);
            edge.raycastTarget = false;
            Place(edge.rectTransform, start + delta * .5f, new Vector2(delta.magnitude, Mathf.Max(1f, style.connectionThickness)));
            edge.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
        }

        buttons = new Button[graph.nodes.Length];
        foreach (var node in graph.nodes)
        {
            bool isEvent = node.type == InfiniteMapNodeType.Event;
            bool isMerchant = node.type == InfiniteMapNodeType.Merchant;
            bool isPortal = node.type == InfiniteMapNodeType.Portal;
            Color color = isPortal ? portalColor : isMerchant ? merchantColor : isEvent ? style.eventColor
                : node.anomalyPlan?.HasAnomalies == true ? style.anomalyColor : style.battleColor;
            var tile = Image(node.type.ToString(), content, color);
            Place(tile.rectTransform, Position(node), size);
            var button = tile.gameObject.AddComponent<Button>();
            button.targetGraphic = tile;
            button.transition = previewOffRoute ? Selectable.Transition.None : Selectable.Transition.ColorTint;
            if (isMerchant || isPortal)
            {
                var name = Label("Node label", tile.transform, InfinitePreparationPanel.Text(isPortal ? "infinite.portal.title" : "infinite.merchant.title"), 18f);
                if (isMerchant) name.color = new Color(.14f, .1f, .03f);
                name.enableAutoSizing = true;
                name.fontSizeMin = 7f;
                name.fontSizeMax = 18f;
                Stretch(name.rectTransform, Vector2.zero, Vector2.one, new Vector2(2f, 2f), new Vector2(-2f, -2f));
            }
            int id = node.id;
            button.onClick.AddListener(() =>
            {
                if (openingSelection != null) openingSelection(id);
                else selection = id;
            });
            buttons[id] = button;
        }

        Canvas.ForceUpdateCanvases();
        var available = Array.Find(graph.nodes, node => node.state == InfiniteMapNodeState.Available);
        float offset = available == null ? 0f : Mathf.Max(0f, available.layer * spacing.y - viewport.rect.height * .35f);
        float maxScroll = content.rect.height - viewport.rect.height;
        scroll.verticalNormalizedPosition = maxScroll > 0f ? Mathf.Clamp01(offset / maxScroll) : 0f;
        Refresh(null, true);
    }

    internal void SetOpeningActions(Action<int> onSelect, Action onBack)
    {
        openingSelection = onSelect;
        var back = Image("Back from Infinite map", map.transform, new Color(.15f, .22f, .33f));
        Stretch(back.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(16f, 8f), new Vector2(140f, 48f));
        var button = back.gameObject.AddComponent<Button>();
        button.targetGraphic = back;
        button.onClick.AddListener(() => onBack());
        var label = Label("Back label", back.transform, InfinitePreparationPanel.Text("infinite.back"), 22f);
        Stretch(label.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        status.rectTransform.offsetMin = new Vector2(152f, 8f);
    }

    internal InfiniteEventView OpenEvent(InfiniteEventView prefab)
    {
        map.SetActive(false);
        if (eventView == null) eventView = UnityEngine.Object.Instantiate(prefab, root.transform, false);
        return eventView;
    }

    internal void CloseEvent()
    {
        if (eventView == null) return;
        eventView.gameObject.SetActive(false);
        UnityEngine.Object.Destroy(eventView.gameObject);
        eventView = null;
        map.SetActive(true);
        Refresh(null, true);
    }

    internal InfiniteMerchantView OpenMerchant(InfiniteMerchantSettings settings)
    {
        map.SetActive(false);
        merchantView = settings.view != null ? UnityEngine.Object.Instantiate(settings.view, root.transform)
            : InfiniteMerchantLayout.Create(root.transform);
        merchantView.Initialize(settings);
        return merchantView;
    }

    internal void CloseMerchant()
    {
        merchantView.gameObject.SetActive(false);
        UnityEngine.Object.Destroy(merchantView.gameObject);
        merchantView = null;
        map.SetActive(true);
        Refresh(null, true);
    }

    internal void ShowPortal()
    {
        ClosePortalView();
        portalDestinations = graph.portalSelecting && graph.portalTarget == 0;
        map.SetActive(portalDestinations);
        if (portalDestinations)
        {
            Refresh(InfinitePreparationPanel.Text("infinite.portal.destination"), true);
            portalCancel = PortalButton(map.transform, "infinite.portal.cancel", PortalAction.Cancel,
                Vector2.zero, Vector2.zero, new Vector2(16f, 8f), new Vector2(152f, 48f)).gameObject;
            status.rectTransform.offsetMin = new Vector2(160f, 8f);
            return;
        }
        var panel = Image("Portal visit", root.transform, new Color(.04f, .06f, .1f, .99f));
        portalPanel = panel.gameObject;
        Stretch(panel.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        string titleKey = graph.portalSelecting ? "infinite.portal.destination" : "infinite.portal.title";
        var title = Label("Portal title", panel.transform, InfinitePreparationPanel.Text(titleKey), 38f);
        Stretch(title.rectTransform, new Vector2(.1f, .6f), new Vector2(.9f, .74f), Vector2.zero, Vector2.zero);
        var primary = PortalButton(panel.transform, graph.portalSelecting ? "infinite.portal.confirm" : "infinite.portal.activate",
            graph.portalSelecting ? PortalAction.Confirm : PortalAction.Activate, new Vector2(.15f, .44f), new Vector2(.85f, .53f));
        primary.interactable = graph.portalSelecting || Array.Exists(graph.nodes, node => graph.CanTeleportTo(node.id));
        PortalButton(panel.transform, graph.portalSelecting ? "infinite.portal.cancel" : "infinite.portal.continue",
            graph.portalSelecting ? PortalAction.Cancel : PortalAction.Continue, new Vector2(.15f, .31f), new Vector2(.85f, .40f));
        portalStatus = Label("Portal status", panel.transform, "", 22f);
        Stretch(portalStatus.rectTransform, new Vector2(.1f, .16f), new Vector2(.9f, .26f), Vector2.zero, Vector2.zero);
    }

    private Button PortalButton(Transform parent, string key, PortalAction value, Vector2 min, Vector2 max,
        Vector2 offsetMin = default, Vector2 offsetMax = default)
    {
        var image = Image("Portal action", parent, portalColor);
        Stretch(image.rectTransform, min, max, offsetMin, offsetMax);
        var button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(() => portalAction = value);
        var label = Label("Portal action label", image.transform, InfinitePreparationPanel.Text(key), 24f);
        Stretch(label.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        return button;
    }

    internal PortalAction TakePortalAction()
    {
        var result = portalAction;
        portalAction = PortalAction.None;
        return result;
    }

    internal void ShowPortalError()
    {
        var label = portalDestinations ? status : portalStatus;
        label.text = InfinitePreparationPanel.Text("infinite.error.save");
    }

    internal void ClosePortalView()
    {
        Remove(ref portalPanel);
        Remove(ref portalCancel);
        portalDestinations = false;
        portalAction = PortalAction.None;
        selection = -1;
        status.rectTransform.offsetMin = new Vector2(16f, 8f);
        map.SetActive(true);
        Refresh(null, true);

        static void Remove(ref GameObject value)
        {
            if (value == null) return;
            value.SetActive(false);
            UnityEngine.Object.Destroy(value);
            value = null;
        }
    }

    public int TakeSelection()
    {
        int id = selection;
        selection = -1;
        return id;
    }

    public void Refresh(string message, bool canSelect)
    {
        status.text = message ?? string.Empty;
        foreach (var node in graph.nodes)
        {
            buttons[node.id].interactable = canSelect && (portalDestinations ? graph.CanTeleportTo(node.id)
                : node.state == InfiniteMapNodeState.Available || graph.CanTransit(node.id)
                    || previewOffRoute && graph.routePosition == 0 && node.type != InfiniteMapNodeType.Portal);
            if (node.type == InfiniteMapNodeType.Merchant)
                buttons[node.id].targetGraphic.color = node.state switch
                {
                    InfiniteMapNodeState.Unavailable => Color.Lerp(merchantColor, Color.gray, .68f),
                    InfiniteMapNodeState.Completed => new Color(.55f, .5f, .32f),
                    _ => merchantColor
                };
            if (node.type == InfiniteMapNodeType.Portal)
                buttons[node.id].targetGraphic.color = node.state switch
                {
                    InfiniteMapNodeState.Completed => new Color(.38f, .31f, .44f),
                    InfiniteMapNodeState.Unavailable => Color.Lerp(portalColor, Color.gray, .5f),
                    _ => portalColor
                };
        }
    }

    public void Dispose()
    {
        if (root == null) return;
        root.SetActive(false);
        UnityEngine.Object.Destroy(root);
    }

    private static RectTransform Rect(string name, Transform parent)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        return rect;
    }

    private static Image Image(string name, Transform parent, Color color)
    {
        var image = Rect(name, parent).gameObject.AddComponent<Image>();
        image.color = color;
        return image;
    }

    private static TMP_Text Label(string name, Transform parent, string text, float size)
    {
        var label = Rect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
        label.text = text;
        label.fontSize = size;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        return label;
    }

    private static void Place(RectTransform rect, Vector2 center, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = Vector2.zero;
        rect.anchoredPosition = center;
        rect.sizeDelta = size;
    }

    private static void Stretch(RectTransform rect, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
    {
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.offsetMin = offsetMin;
        rect.offsetMax = offsetMax;
    }
}

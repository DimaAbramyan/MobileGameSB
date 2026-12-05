using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Zenject;

public sealed class FastGameLevelLauncher : MonoBehaviour
{
    [SerializeField] private Button button;
    [SerializeField] private TMP_Text label;
    [SerializeField] private NewMainMenuTabsController tabsController;
    [SerializeField, Min(0)] private int mapTabIndex = 1;
    [InjectOptional] private LevelProgressService progressService;

    private RectTransform paddedContent;
    private RectTransform mapContent;
    private Vector2 originalContentSize;

    private void Awake()
    {
        if (button == null)
        {
            Debug.LogError($"{nameof(FastGameLevelLauncher)} on {name} has no Button reference.", this);
            return;
        }

        button.onClick.AddListener(StartFastGame);
    }

    private void OnEnable() => Refresh();

    private void OnDestroy()
    {
        if (button != null)
            button.onClick.RemoveListener(StartFastGame);
    }

    public void Refresh()
    {
        if (label != null)
            label.text = "FastGame";
    }

    public void StartFastGame()
    {
        var map = tabsController != null ? tabsController.GetTabWindow(mapTabIndex) : null;
        var classic = map != null ? map.transform.Find("Classic") : null;
        if (classic == null)
        {
            Debug.LogWarning("FastGame could not find the Classic map in the configured map tab.", this);
            return;
        }

        tabsController.NavigateToTab(mapTabIndex);
        var infinite = map.transform.Find("Infinite");
        if (infinite != null) infinite.gameObject.SetActive(false);
        classic.gameObject.SetActive(true);

        var scroll = classic.GetComponentInChildren<ScrollRect>(true);
        if (scroll == null || scroll.content == null || scroll.viewport == null || !scroll.vertical)
            return;

        var target = FindFocusLevel(scroll.content);
        if (target != null)
            CenterLevel(scroll, (RectTransform)target.transform);
    }

    private LoadLevelConfig FindFocusLevel(RectTransform content)
    {
        if (progressService == null)
        {
            var project = ProjectContext.Instance;
            if (project != null && project.Container.HasBinding<LevelProgressService>())
                progressService = project.Container.Resolve<LevelProgressService>();
        }

        LoadLevelConfig lastCompleted = null, firstAvailable = null;
        foreach (var node in content.GetComponentsInChildren<LoadLevelConfig>(true))
        {
            var level = node.LevelConfig;
            if (level == null) continue;
            bool completed = progressService != null
                && (progressService.IsLevelCompleted(level.Id)
                    || progressService.IsLevelCompleted(level.Id, LevelDifficulty.Hard)
                    || progressService.IsLevelCompleted(level.Id, LevelDifficulty.Extreme));
            if (completed && (lastCompleted == null || level.Id > lastCompleted.LevelConfig.Id))
                lastCompleted = node;
            if ((progressService?.CanStartLevel(level) ?? level.RequiredLevel == null)
                && (firstAvailable == null || level.Id < firstAvailable.LevelConfig.Id))
                firstAvailable = node;
        }

        return lastCompleted != null ? lastCompleted : firstAvailable;
    }

    private void CenterLevel(ScrollRect scroll, RectTransform target)
    {
        Canvas.ForceUpdateCanvases();
        var viewport = scroll.viewport;
        float padding = viewport.rect.height * .5f;
        if (padding <= 0f) return;

        if (paddedContent == null)
        {
            // Keep the authored artwork and nodes together and allow edge levels to reach the center.
            mapContent = scroll.content;
            originalContentSize = mapContent.sizeDelta;
            paddedContent = (RectTransform)new GameObject("Classic Scroll Bounds", typeof(RectTransform)).transform;
            paddedContent.SetParent(viewport, false);
            paddedContent.anchorMin = mapContent.anchorMin;
            paddedContent.anchorMax = mapContent.anchorMax;
            paddedContent.pivot = mapContent.pivot;
            paddedContent.anchoredPosition = mapContent.anchoredPosition;
            mapContent.SetParent(paddedContent, false);
            mapContent.anchorMin = Vector2.zero;
            mapContent.anchorMax = Vector2.one;
            scroll.content = paddedContent;
        }

        paddedContent.sizeDelta = originalContentSize + Vector2.up * (2f * padding);
        mapContent.offsetMin = Vector2.up * padding;
        mapContent.offsetMax = Vector2.down * padding;
        Canvas.ForceUpdateCanvases();

        scroll.StopMovement();
        float range = paddedContent.rect.height - viewport.rect.height;
        if (range <= 0f) return;
        float nodeY = viewport.InverseTransformPoint(target.TransformPoint(target.rect.center)).y;
        scroll.verticalNormalizedPosition = Mathf.Clamp01(
            scroll.verticalNormalizedPosition + (nodeY - viewport.rect.center.y) / range);
    }
}

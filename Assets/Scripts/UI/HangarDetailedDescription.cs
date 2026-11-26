using UnityEngine;
using UnityEngine.EventSystems;

public sealed class HangarDetailedDescription : MonoBehaviour, ICancelHandler
{
    [SerializeField] private HangarItemDescriptionView view;
    [SerializeField] private HangarTapScrollRect scroll;
    private ContentProgressService progress;
    private IStatValueResolver resolver;
    private GameObject previousSelection;
    private CraftContentDefinition content;
    public HangarItemDescriptionView View => view;
    public bool IsOpen => gameObject.activeSelf;

    private void OnEnable() { if (scroll != null) scroll.Tapped += Close; }
    private void OnDisable()
    {
        if (scroll != null) scroll.Tapped -= Close;
        if (progress != null) progress.ProgressChanged -= Refresh;
        progress = null; content = null; resolver = null;
    }
    public void Open(CraftContentDefinition item, ContentProgressService service, IStatValueResolver values = null)
    {
        bool wasOpen = gameObject.activeSelf;
        if (progress != null) progress.ProgressChanged -= Refresh;
        content = item; progress = service; resolver = values;
        if (!gameObject.activeSelf) gameObject.SetActive(true);
        transform.SetAsLastSibling();
        if (EventSystem.current != null)
        {
            if (!wasOpen) previousSelection = EventSystem.current.currentSelectedGameObject;
            EventSystem.current.SetSelectedGameObject(gameObject);
        }
        if (progress != null) progress.ProgressChanged += Refresh;
        Refresh(); scroll.StopMovement(); scroll.verticalNormalizedPosition = 1f;
    }
    private void Refresh() => view.Bind(content, CraftProgressionText.GetUpgradeLevel(content, progress), resolver);
    public void Close()
    {
        if (!gameObject.activeSelf) return;
        gameObject.SetActive(false);
        if (EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(previousSelection != null && previousSelection.activeInHierarchy ? previousSelection : null);
        previousSelection = null;
    }
    public void OnCancel(BaseEventData data) { Close(); data.Use(); }
    private void Update() { if (Input.GetKeyDown(KeyCode.Escape)) Close(); }
}

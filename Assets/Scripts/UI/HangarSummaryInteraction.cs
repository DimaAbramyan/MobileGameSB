using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;

/// <summary>Attached to the summary scroll's background; children bubble clicks to this handler.</summary>
public sealed class HangarSummaryInteraction : MonoBehaviour, IPointerClickHandler
{
    [SerializeField] private HangarCatalogController hangar;
    [SerializeField] private UnityEvent onOpen = new();
    public void OnPointerClick(PointerEventData data)
    {
        if (data.button != PointerEventData.InputButton.Left || data.dragging) return;
        if (hangar != null) hangar.OpenDetailedDescription();
        else onOpen.Invoke();
    }
}

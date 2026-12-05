using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class ShipSelectionCard : MonoBehaviour
{
    [SerializeField] private Image icon;
    [SerializeField] private TMP_Text shipName, state, barriers;
    [SerializeField] private Button button;
    [SerializeField] private CanvasGroup appearance;
    [SerializeField] private SegmentedShipVitals vitals;
    private ShipSelectionCandidate candidate;
    internal bool CanSelect => button.interactable;

    internal void Bind(ShipSelectionCandidate member, bool available, Action<ShipSelectionCandidate> select)
    {
        candidate = member;
        var ship = member.Ship;
        icon.sprite = member.Icon;
        icon.enabled = icon.sprite != null;
        shipName.text = member.Name;
        state.text = ShipSelection.Text(ship.IsDestroyed ? "destroyed" : "alive").GetLocalizedString();
        barriers.text = ShipSelection.Text("barriers",
            ship.GetBarrier(ShipBarrierType.Permanent).ToString("0.##"),
            ship.GetBarrier(ShipBarrierType.Temporary).ToString("0.##")).GetLocalizedString();
        vitals.Bind(ship);
        SetAvailable(available);
        button.onClick.AddListener(() => select(candidate));
    }

    internal void RefreshAvailability(Func<ShipSelectionCandidate, bool> eligible)
        => SetAvailable(candidate.Ship != null && eligible(candidate));

    private void SetAvailable(bool available)
    {
        button.interactable = available;
        appearance.alpha = available ? 1f : .45f;
    }
}

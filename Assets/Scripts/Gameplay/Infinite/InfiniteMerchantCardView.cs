using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class InfiniteMerchantCardView : MonoBehaviour
{
    [SerializeField] internal Image icon;
    [SerializeField] internal TMP_Text heading, details, actionLabel;
    [SerializeField] internal Button action;

    internal void Show(InfiniteMerchantRow row, System.Action<InfiniteMerchantRow> select)
    {
        heading.text = row.Title;
        details.text = row.Details;
        details.gameObject.SetActive(!string.IsNullOrEmpty(row.Details));
        icon.sprite = row.Icon;
        icon.gameObject.SetActive(row.Icon != null);
        actionLabel.text = row.Button;
        action.interactable = row.Available;
        action.onClick.RemoveAllListeners();
        action.onClick.AddListener(() => select(row));
    }
}

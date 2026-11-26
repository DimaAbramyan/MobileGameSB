using System.Collections.Generic;
using UnityEngine;
using TMPro;

public sealed class CosmeticRewardView : MonoBehaviour
{
    public CosmeticCatalog catalog;
    public CraftUIButton cardPrefab;
    public Transform contentRoot;
    public TMP_Text statusText;
    private readonly List<CraftUIButton> cards = new();
    public void Present(CosmeticRewardReceipt receipt, SavePersistenceStatus status)
    {
        if (cardPrefab == null || contentRoot == null) return;
        int count = receipt?.awards?.Count ?? 0;
        while (cards.Count < count) cards.Add(Instantiate(cardPrefab, contentRoot));
        string state = status == SavePersistenceStatus.Saved ? "Unlocked"
            : status == SavePersistenceStatus.PendingRetry ? "Pending save" : "Not saved";
        if (statusText != null) statusText.text = count == 0 ? string.Empty : state;
        var definitions = catalog != null ? catalog.ReadItems() : null;
        for (int i = 0; i < cards.Count; i++)
        {
            cards[i].gameObject.SetActive(i < count);
            if (i >= count) continue;
            var award = receipt.awards[i];
            CosmeticItem item = definitions != null ? definitions.Find(x => x.ContentId == award.contentId) : default;
            if (item.ContentId != award.contentId)
                item = new CosmeticItem(award.type, award.contentId, award.displayName, award.rarity, true, null, null);
            cards[i].SetShip(CosmeticPresentation.Label(item, catalog, state), item.Icon);
            cards[i].SetAvailability(status == SavePersistenceStatus.Saved);
            cards[i].SetInteractable(false);
        }
    }
}

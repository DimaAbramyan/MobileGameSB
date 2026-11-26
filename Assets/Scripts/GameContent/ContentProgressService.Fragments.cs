using UnityEngine;

public sealed partial class ContentProgressService
{
    public int GetFragments(CraftContentDefinition content)
    {
        if (content == null) return 0;
        return FragmentRewardService.FindBalance(saveManager.ReadProgression().content, content.Id, content.Rarity)?.amount ?? 0;
    }
    public bool IsWishlisted(CraftContentDefinition content)
        => content != null && saveManager.ReadProgression().content.wishlistIds.Contains(content.Id);
    public bool ToggleWishlist(CraftContentDefinition content)
    {
        if (content == null || string.IsNullOrWhiteSpace(content.Id) || PersistenceStatus == SavePersistenceStatus.ReadOnly) return false;
        saveManager.UpdateProgression(data =>
        {
            if (!data.content.wishlistIds.Remove(content.Id)) data.content.wishlistIds.Add(content.Id);
        }, true);
        analytics?.WishlistChanged(content, IsWishlisted(content), PersistenceStatus);
        ProgressChanged?.Invoke();
        return true;
    }
}

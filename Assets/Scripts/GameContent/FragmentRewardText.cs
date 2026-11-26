using System.Text;
using UnityEngine.Localization;

public static class FragmentRewardText
{
    public static string Localize(string key, params object[] arguments)
    {
        var value = new LocalizedString("UI", "fragments." + key) { Arguments = arguments };
        return value.GetLocalizedString();
    }
    public static string Describe(FragmentRewardReceipt receipt, ContentCatalogService catalog)
    {
        if (receipt == null) return string.Empty;
        var text = new StringBuilder(Localize("received"));
        foreach (var award in receipt.awards)
        {
            string name = award.contentId;
            if (catalog != null)
            {
                if (catalog.TryGetHull(award.contentId, out var hull)) name = hull.DisplayName;
                else if (catalog.TryGetWeapon(award.contentId, out var weapon)) name = weapon.DisplayName;
            }
            text.Append('\n').Append(Localize("award", name, Localize("rarity." + award.rarity), award.amount));
        }
        foreach (var entry in receipt.entries)
        {
            if (entry.usedFallback) text.Append('\n').Append(Localize("fallback"));
            if (entry.issue != FragmentRewardIssue.None)
                text.Append('\n').Append(Localize("issue." + entry.issue));
        }
        return text.ToString();
    }
}

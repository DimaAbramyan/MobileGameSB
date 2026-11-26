using UnityEngine;

/// <summary>Context-owned entry point to the shared item windows. Does not navigate or mutate content.</summary>
public sealed class ItemDetailedDescriptionPresenter : MonoBehaviour
{
    [SerializeField] private HangarDetailedDescription shipDescription;
    [SerializeField] private HangarDetailedDescription weaponDescription;
    public HangarDetailedDescription OpenDescription { get; private set; }

    public void Open(CraftContentDefinition content, ContentProgressService progress, StatBlocksView source = null)
    {
        OpenDescription = OpenWindow(content, progress, source, shipDescription, weaponDescription, OpenDescription);
    }

    public static HangarDetailedDescription OpenWindow(CraftContentDefinition content, ContentProgressService progress,
        StatBlocksView source, HangarDetailedDescription shipWindow, HangarDetailedDescription weaponWindow,
        HangarDetailedDescription previous)
    {
        if (content == null) return previous;
        var window = content is HullContentDefinition ? shipWindow : content is WeaponContentDefinition ? weaponWindow : null;
        if (window == null)
        {
            Debug.LogError("Item detailed description window is not connected for " + content.name);
            return previous;
        }
        var resolver = source != null && source.Meta == HangarItemDescriptionView.MetaFor(content) ? source.ValueResolver : null;
        if (previous != null && previous != window) previous.Close();
        window.Open(content, progress, resolver);
        return window;
    }

    private void OnDisable()
    {
        OpenDescription?.Close();
        OpenDescription = null;
    }
}

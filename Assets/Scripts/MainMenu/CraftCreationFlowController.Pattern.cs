using System;
using System.Collections.Generic;

public sealed partial class CraftCreationFlowController
{
    private readonly Dictionary<string, ShipPatternSettings> patternDrafts = new();
    private ShipPatternSettings selectedPattern = new();
    public ShipPatternSettings SelectedPattern => selectedPattern.Copy();
    public event Action PatternChanged;
    public void SetPatternSettings(ShipPatternSettings settings)
    {
        if (cosmetics != null && !cosmetics.CanEquip(CosmeticType.Paint, settings?.patternId ?? "none")) return;
        selectedPattern = settings?.Copy() ?? new ShipPatternSettings();
        if (SelectedHull != null)
        {
            var catalog = SelectedHull.patternCatalog;
            if (catalog == null || catalog.Find(selectedPattern.patternId) == null) selectedPattern.patternId = "none";
            patternDrafts[SelectedHull.Id] = selectedPattern.Copy();
        }
        hullPreview?.ApplyPattern(SelectedHull != null ? SelectedHull.patternCatalog : null, selectedPattern);
        PatternChanged?.Invoke();
    }
    private void SelectHullPattern() => SetPatternSettings(SelectedHull != null && patternDrafts.TryGetValue(SelectedHull.Id, out var draft) ? draft : null);
}

using System;
using System.Collections.Generic;

public sealed partial class CraftCreationFlowController
{
    private readonly Dictionary<string, ShipSurfaceSettings> surfaceDrafts = new();
    private ShipSurfaceSettings selectedSurface = new();
    public ShipSurfaceSettings SelectedSurface => selectedSurface.Copy();
    public event Action SurfaceChanged;

    public void SetSurfaceSettings(ShipSurfaceSettings settings)
    {
        if (cosmetics != null && !cosmetics.CanEquip(CosmeticType.Material, settings?.materialId ?? "matte")) return;
        selectedSurface = settings?.Copy() ?? new ShipSurfaceSettings();
        if (SelectedHull != null)
        {
            var catalog = SelectedHull.surfaceCatalog;
            if (catalog != null && catalog.Find(selectedSurface.materialId) == null)
                selectedSurface.materialId = "matte";
            surfaceDrafts[SelectedHull.Id] = selectedSurface.Copy();
        }
        hullPreview?.ApplySurface(SelectedHull != null ? SelectedHull.surfaceCatalog : null, selectedSurface);
        SurfaceChanged?.Invoke();
    }

    private void SelectHullSurface()
    {
        SetSurfaceSettings(SelectedHull != null && surfaceDrafts.TryGetValue(SelectedHull.Id, out var draft)
            ? draft : null);
    }
}

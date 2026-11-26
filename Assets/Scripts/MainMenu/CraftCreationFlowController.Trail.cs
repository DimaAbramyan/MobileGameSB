using System;
using System.Collections.Generic;
public sealed partial class CraftCreationFlowController
{
    private void RestoreShipTrail(HullContentDefinition hull, SaveShip ship)
        => SetTrailSettings(ship.trail);
    private readonly Dictionary<string,ShipTrailSettings> trailDrafts = new();
    private ShipTrailSettings selectedTrail = new ShipTrailSettings();
    public ShipTrailSettings SelectedTrail => selectedTrail.Copy();
    public event Action TrailChanged;
    public void SetTrailSettings(ShipTrailSettings settings)
    {
        if (cosmetics != null && !cosmetics.CanEquip(CosmeticType.Trail, settings?.styleId ?? "none")) return;
        selectedTrail = settings?.Copy() ?? new ShipTrailSettings();
        if(SelectedHull!=null)trailDrafts[SelectedHull.Id]=selectedTrail.Copy();
        TrailChanged?.Invoke();
    }
    private void SelectHullTrail() => SetTrailSettings(SelectedHull!=null && trailDrafts.TryGetValue(SelectedHull.Id,out var trail) ? trail : null);
}

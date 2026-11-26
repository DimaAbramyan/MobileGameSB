using UnityEngine;

public sealed partial class HullPreviewController
{
    public void ApplySurface(ShipSurfaceCatalog catalog, ShipSurfaceSettings settings)
    {
        if (previewInstance != null)
            ShipColorMaterialApplier.ForShip(previewInstance).ApplySurface(catalog, settings);
    }
}

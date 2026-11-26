public sealed partial class HullPreviewController
{
    public void ApplyPattern(ShipPatternCatalog catalog, ShipPatternSettings settings)
    {
        if (previewInstance != null) ShipColorMaterialApplier.ForShip(previewInstance).ApplyPattern(catalog, settings);
    }
}

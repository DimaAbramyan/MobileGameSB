using UnityEngine;

/// <summary>Explicit test action; no per-frame palette polling and no Workshop persistence.</summary>
public sealed class PixelTrailPaletteDemo : MonoBehaviour
{
    public ShipPixelTrailController ship;
    public Color baseColor = Color.red;
    [Min(-1), Tooltip("-1 changes all engines; otherwise a zero-based source index.")] public int sourceIndex = -1;
    private void Start() => ApplyColor();
    [ContextMenu("Apply Runtime Trail Color")]
    public void ApplyColor()
    {
        if (!Application.isPlaying || ship == null) return;
        if (sourceIndex < 0) ship.SetBaseColor(baseColor); else ship.SetSourceBaseColor(sourceIndex, baseColor);
    }
}

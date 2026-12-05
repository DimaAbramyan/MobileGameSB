using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public class SaveData
{
    public ShipTrailSettings trail = new ShipTrailSettings();
    public ShipSurfaceSettings surface = new ShipSurfaceSettings();
    public ShipPatternSettings pattern = new ShipPatternSettings();
    public ShipColorPalette colors = new ShipColorPalette();
    public int shipId;
    public string hullContentId;
    public string shipName;
    public string runShipId;
    public WeaponDataSer[] WeaponData;

    public SaveShip ConvertToSaveShip ()
    {
        return new SaveShip (shipId, WeaponData, shipName, "")
        {
            colors = colors?.Clone() ?? new ShipColorPalette(),
            trail = trail?.Copy() ?? new ShipTrailSettings(),
            surface = surface?.Copy() ?? new ShipSurfaceSettings(),
            pattern = pattern?.Copy() ?? new ShipPatternSettings(),
            hullContentId = hullContentId
        };
    }
}


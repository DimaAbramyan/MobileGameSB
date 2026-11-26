using System;
using System.Collections.Generic;
[Serializable] public sealed class HullTrailSaveData { public string hullId; public ShipTrailSettings settings=new ShipTrailSettings(); }
public partial class SaveManager
{
    public ShipTrailSettings ReadHullTrail(string hullId)
    {
        InitializeProfile();
        if(profile.hullTrails!=null)foreach(var entry in profile.hullTrails)if(entry.hullId==hullId)return entry.settings?.Copy()??new ShipTrailSettings();
        return null;
    }
    public bool SetHullTrail(string hullId,ShipTrailSettings settings)
    {
        if(string.IsNullOrEmpty(hullId)||settings==null)return false;
        return Update(p=>{p.hullTrails ??= new List<HullTrailSaveData>();foreach(var e in p.hullTrails)if(e.hullId==hullId){e.settings=settings.Copy();return;}p.hullTrails.Add(new HullTrailSaveData {hullId=hullId,settings=settings.Copy()});},true);
    }
}

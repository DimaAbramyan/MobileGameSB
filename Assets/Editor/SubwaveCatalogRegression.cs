using System;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static class SubwaveCatalogRegression
{
    static void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
    static void Set(Object target, string field, Action<SerializedProperty> change)
    { var so = new SerializedObject(target); change(so.FindProperty(field)); so.ApplyModifiedPropertiesWithoutUndo(); }
    sealed class Fixture : IDisposable
    {
        public readonly SubwaveCatalog catalog = ScriptableObject.CreateInstance<SubwaveCatalog>();
        public readonly List<SubwaveDefinition> definitions = new();
        public WaveCompositionBlueprint b;
        public Fixture()
        {
            for (int i = 0; i < 3; i++)
            {
                var d = SubwaveCatalogDemoAssets.Definition(WaveBlueprintDemoAssets.Source(i), "Source " + i, "test-" + i,
                    SubwaveSizeCategory.Small, SubwaveCatalogDemoAssets.Rectangle(0, 0, 4, 4), new Vector2(2, 2));
                definitions.Add(d); catalog.Add(d);
            }
            b = SubwaveCatalogDemoAssets.Manual(catalog);
        }
        public void Auto(int width = 8, int height = 4)
        {
            Object.DestroyImmediate(b); b = ScriptableObject.CreateInstance<WaveCompositionBlueprint>(); b.Initialize(SubwaveCatalogDemoAssets.Field); b.UseCatalog(catalog);
            var g = b.AddGroup("test"); g.id = "auto"; g.settings.minSubwaves = g.settings.maxSubwaves = 2; g.settings.allowPartial = false;
            WaveBlueprintDemoAssets.PaintRect(b, 0, 15, width, height, WaveBlueprintCellType.Linked, g.id);
        }
        public WaveBlueprintPlan Plan(int seed = 42) => WaveBlueprintGenerator.Generate(b, seed);
        public void Dispose() { Object.DestroyImmediate(b); Object.DestroyImmediate(catalog); foreach (var d in definitions) Object.DestroyImmediate(d); }
    }
    static void Executable(WaveBlueprintPlan plan)
    { Check(plan.IsValid, string.Join("\n", plan.errors)); var errors = WaveBlueprintBinding.Validate(plan, true); Check(errors.Count == 0, string.Join("\n", errors)); }

    public static void Identity()
    {
        using var f = new Fixture(); string id = f.definitions[0].ContentId;
        Set(f.definitions[0], "displayName", p => p.stringValue = "Renamed"); Check(f.definitions[0].ContentId == id, "Rename changed stable identity");
        var clone = Object.Instantiate(f.definitions[0]); try { clone.NewIdentity(); Check(clone.ContentId != id && clone.ContentVersion == 1, "Duplicate identity/version incorrect"); } finally { Object.DestroyImmediate(clone); }
        Set(f.definitions[1], "contentId", p => p.stringValue = id); Check(f.catalog.ValidateIdentity().Count > 0 && !f.Plan().IsValid, "Duplicate ContentId accepted");
    }
    public static void MaskValidation()
    {
        using var f = new Fixture(); var d = f.definitions[0];
        foreach (var mask in new[] { Array.Empty<Vector2Int>(), new[] { Vector2Int.zero, Vector2Int.zero }, new[] { new Vector2Int(int.MinValue, 0) } })
        { d.SetGeometry(mask, new Vector2(.5f, .5f)); Check(d.Validate(false).Count > 0, "Invalid footprint accepted"); }
        d.SetGeometry(new[] { Vector2Int.zero }, new Vector2(float.NaN, 0)); Check(d.Validate(false).Count > 0, "NaN Anchor accepted");
        d.SetGeometry(new[] { Vector2Int.zero }, new Vector2(2, 2)); Check(d.Validate(false).Count > 0, "Outside Anchor accepted");
    }
    public static void ConnectedShapes()
    {
        using var f = new Fixture(); var d = f.definitions[0];
        d.SetGeometry(new[] { Vector2Int.zero, Vector2Int.one }, new Vector2(.5f, .5f)); Check(d.Validate(false).Count > 0, "Diagonal considered four-connected");
        foreach (var mask in new[] {
            new[] { new Vector2Int(-1,0), Vector2Int.zero, Vector2Int.up },
            new[] { Vector2Int.left, Vector2Int.zero, Vector2Int.right, Vector2Int.down } })
        { d.SetGeometry(mask, new Vector2(.5f, .5f)); Check(d.Validate(false).Count == 0, "Valid negative L/T rejected"); }
    }
    public static void Compatibility()
    {
        using var f = new Fixture(); var source = Object.Instantiate(f.definitions[0].SourcePrefab);
        try
        {
            source.SetActive(false);
            var formation = source.GetComponent<DirectedEnemySubWave>().Formation;
            formation.GetType().GetField("formationCoordinateSpace", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
                .SetValue(formation, DirectedWaveCoordinateSpace.World);
            Set(f.definitions[0], "sourcePrefab", p => p.objectReferenceValue = source);
            Check(f.definitions[0].Validate().Count > 0, "Absolute World source accepted");
            var plan = f.Plan(); Executable(plan); Check(plan.warnings.Count > 0, "Excluded source has no diagnostic");
            foreach (var p in plan.placements) Check(p.sourceContentId != f.definitions[0].ContentId, "Incompatible source selected");
        }
        finally { Object.DestroyImmediate(source); }
    }
    public static void StaticSafety()
    {
        using var f = new Fixture(); f.definitions[0].SetGeometry(new[] { Vector2Int.zero }, new Vector2(.5f, .5f));
        Check(!WaveBlueprintGenerator.CatalogBoundsFit(f.definitions[0], f.b.Field), "Sprite overflow not caught");
        var plan = f.Plan(); Executable(plan); Check(plan.warnings.Count > 0, "Overflow exclusion not explained");
    }
    public static void ManualAuto()
    {
        using var f = new Fixture(); var p = f.Plan(); Executable(p); Check(p.placements.Count == 3, "Manual AutoSelect missing sources");
        foreach (var slot in p.placements)
        {
            var sub = f.b.Groups[0].subgroups.Find(s => s.id == slot.subgroupId);
            foreach (int cell in slot.cells) Check(sub.cells.Contains(cell), "Footprint left manual slot");
        }
    }
    public static void FixedSource()
    {
        using var f = new Fixture(); var sub = f.b.Groups[0].subgroups[0]; sub.selectionMode = SubwaveSelectionMode.FixedSource; sub.fixedSource = f.definitions[2];
        var plan = f.Plan(); Executable(plan); Check(plan.placements[0].sourceContentId == f.definitions[2].ContentId, "Fixed Source substituted");
        f.definitions[2].SetGeometry(SubwaveCatalogDemoAssets.Rectangle(0,0,6,4), new Vector2(3,2));
        f.b.Groups[0].settings.allowPartial = true; Check(!f.Plan().IsValid, "Oversized Fixed Source silently replaced or downgraded to partial warning");
    }
    public static void DisabledAndFilters()
    {
        using var f = new Fixture(); Set(f.definitions[0], "enabledForGeneration", p => p.boolValue = false);
        Set(f.definitions[1], "sizeCategory", p => p.enumValueIndex = (int)SubwaveSizeCategory.Medium);
        var plan = f.Plan(); Executable(plan); foreach (var p in plan.placements) Check(p.sourceContentId == "test-2", "Disabled/size filter ignored");
        f.b.Groups[0].settings.allowedContentIds.Add("test-0"); Check(!f.Plan().IsValid, "Allowed IDs filter ignored");
    }
    public static void LocalSizeFilter()
    {
        using var f = new Fixture(); f.b.Groups[0].subgroups[1].allowedSizes = SubwaveSizeCategories.Large;
        Check(!f.Plan().IsValid, "Local subgroup size filter ignored");
    }
    public static void AutomaticRealPacking()
    {
        using var f = new Fixture(); f.Auto(); var plan = f.Plan(); Executable(plan); Check(plan.placements.Count == 2, "Real packing failed");
        foreach (var p in plan.placements) Check(p.localFootprint.Length == 16 && p.source != null && p.maskId == p.sourceContentId, "Prototype placeholder in catalog plan");
        f.b.Groups[0].settings.masks.Add(new WaveBlueprintMask { cells = Array.Empty<Vector2Int>() });
        Executable(f.Plan()); // Legacy masks must be entirely ignored in explicit catalog mode.
    }
    public static void AlternativeSearch()
    {
        using var f = new Fixture(); f.Auto(); f.definitions[0].SetGeometry(SubwaveCatalogDemoAssets.Rectangle(0,0,6,4), new Vector2(3,2));
        f.b.Groups[0].settings.leaveUnused = false;
        for (int seed = 0; seed < 32; seed++)
        { var p = f.Plan(seed); Executable(p); Check(p.placements.Count == 2 && p.placements[0].cells.Length == 16, "Large greedy source blocked feasible small alternatives"); }
    }
    public static void LimitsAndAttempts()
    {
        using var f = new Fixture(); f.Auto(4,4); Check(!f.Plan().IsValid, "Impossible minimum accepted");
        f.b.Groups[0].settings.maximumAttempts = 1; f.b.Groups[0].settings.allowPartial = true;
        var p = f.Plan(); Check(p.IsValid && p.warnings.Count > 0 && p.placements.Count <= 1, "Bounded partial search failed");
        f.b.Groups[0].settings.maximumAttempts = 100001; Check(!f.Plan().IsValid, "Unbounded attempt setting accepted");
    }
    public static void GlobalInstanceCap()
    {
        using var f = new Fixture(); f.b.Groups[0].settings.allowedContentIds.Add("test-0");
        Set(f.definitions[0], "maxInstancesPerComposition", p => p.intValue = 2);
        Check(!f.Plan().IsValid, "Per-composition cap ignored across manual slots");
        f.Auto(); f.b.Groups[0].settings.allowedContentIds.Add("test-0");
        WaveBlueprintDemoAssets.PaintRect(f.b, 0, 8, 4, 4, WaveBlueprintCellType.Free);
        f.b.FreeSettings.allowedContentIds.Add("test-0"); f.b.FreeSettings.maxSubwaves = 1;
        var plan = f.Plan(); Check(plan.IsValid && plan.placements.Count == 2 && plan.warnings.Count > 0, "Free ignored Linked global instance reservation");
    }
    public static void LinkedThenFree()
    {
        using var f = new Fixture(); Object.DestroyImmediate(f.b); f.b = SubwaveCatalogDemoAssets.Auto(f.catalog, true);
        var plan = f.Plan(); Executable(plan); Check(plan.placements.Count == 5, "Linked/Free count mismatch");
        bool sawFree = false; var used = new HashSet<int>();
        foreach (var p in plan.placements)
        {
            bool free = p.groupId.StartsWith("free-", StringComparison.Ordinal); if (free) sawFree = true; else Check(!sawFree, "Linked placed after Free");
            foreach (int cell in p.cells) Check(used.Add(cell) && f.b.GetCell(cell).type == (free ? WaveBlueprintCellType.Free : WaveBlueprintCellType.Linked), "Reservation overlap/ownership violation");
        }
    }
    public static void FreeOverrides()
    {
        using var f = new Fixture(); f.Auto(); WaveBlueprintDemoAssets.PaintRect(f.b, 0, 8, 4, 4, WaveBlueprintCellType.Free);
        var region = f.b.FreeRegions()[0]; var item = new WaveBlueprintFreeOverride { regionId = WaveBlueprintGeometry.RegionId(region), exactCells = new List<int>(region) };
        item.settings.maxSubwaves = 1; item.settings.allowedContentIds.Add("test-1"); item.settings.spawnTime = new WaveBlueprintSpawnRange(9,9); f.b.FreeOverrides.Add(item);
        var p = f.Plan(); Executable(p); Check(p.placements[2].startTime == 9 && p.placements[2].sourceContentId == "test-1", "Free Override ignored");
        f.b.SetCell(8 * 13 + 4, WaveBlueprintCellType.Free); Check(!f.Plan().IsValid, "Changed Free geometry silently reassigned override");
    }
    public static void DeterminismAndCatalogOrder()
    {
        using var f = new Fixture(); f.Auto(); var oldRandom = UnityEngine.Random.state;
        try
        {
            string before = JsonUtility.ToJson(f.b); UnityEngine.Random.InitState(91); float expected = UnityEngine.Random.value; UnityEngine.Random.InitState(91);
            var p = f.Plan(); Check(UnityEngine.Random.value == expected, "Catalog consumed Unity Random"); string json = JsonUtility.ToJson(p);
            Check(json == JsonUtility.ToJson(f.Plan()), "Repeated seed differs");
            Set(f.catalog, "entries", a => a.MoveArrayElement(0, 2)); Check(json == JsonUtility.ToJson(f.Plan()), "Catalog reorder changed result");
            Check(before == JsonUtility.ToJson(f.b), "Generation mutated blueprint");
            Check(json != JsonUtility.ToJson(f.Plan(43)), "Seed alternatives unavailable");
        }
        finally { UnityEngine.Random.state = oldRandom; }
    }
    public static void PlanMetadata()
    {
        using var f = new Fixture(); Set(f.definitions[0], "contentVersion", p => p.intValue = 7);
        f.b.Groups[0].settings.allowedContentIds.Add("test-0"); var p = f.Plan(); Executable(p);
        foreach (var slot in p.placements) Check(slot.sourceVersion == 7 && slot.sourceContentId == "test-0" && slot.source == f.definitions[0].SourcePrefab, "Plan lost source/version");
        var restored = JsonUtility.FromJson<WaveBlueprintPlan>(JsonUtility.ToJson(p)); Executable(restored);
        p.placements[0].localFootprint[0] = new Vector2Int(100,100); Check(WaveBlueprintBinding.Validate(p, true).Count > 0 && restored.placements[0].localFootprint[0].x != 100, "Local footprint not independent/validated");
    }
    public static void AnchorCoordinates()
    {
        using var f = new Fixture(); var d = f.definitions[0]; d.SetGeometry(SubwaveCatalogDemoAssets.Rectangle(-3,-2,6,6), new Vector2(-.25f,.25f));
        f.Auto(6,6); f.b.Groups[0].settings.minSubwaves = f.b.Groups[0].settings.maxSubwaves = 1; f.b.Groups[0].settings.allowedContentIds.Add("test-0");
        var p = f.Plan(); Executable(p); var slot = p.placements[0]; Check(slot.anchor == new Vector2(2.75f,17.25f), "Negative local Anchor offset lost");
        var host = new GameObject("Catalog anchor test") { hideFlags = HideFlags.HideAndDontSave };
        try
        {
            host.AddComponent<WaveComposition>().Configure(p); Check(host.GetComponent<WaveComposition>().TryResolve(null,0,out var offsets,out string error,host.transform),error);
            var source = slot.source.GetComponent<DirectedEnemySubWave>(); Vector3 center = Vector3.zero;
            for (int i=0; i<source.GetSimulationEnemyCount(); i++) center += source.GetSimulationFormationPosition(i,host.transform);
            center /= source.GetSimulationEnemyCount(); Check(Vector3.Distance(center + offsets[0], f.b.Field.GridToWorld(slot.anchor)) < .0001f, "Runtime differs from mask Anchor");
        }
        finally { Object.DestroyImmediate(host); }
    }
    public static void TimeInheritance()
    {
        using var f = new Fixture(); f.b.Groups[0].settings.spawnTime = new WaveBlueprintSpawnRange(8,8); f.b.Groups[0].subgroups[1].inheritTime = true;
        var p = f.Plan(); Executable(p); Check(p.placements[0].startTime == 0 && p.placements[1].startTime == 8 && p.placements[2].startTime == 4, "Catalog time inheritance lost");
    }
    public static void PersistenceAndUndo()
    {
        using var f = new Fixture(); var d = Object.Instantiate(f.definitions[0]);
        string path = SubwaveCatalogDemoAssets.Folder + "/test-" + Guid.NewGuid().ToString("N") + ".asset";
        try
        {
            AssetDatabase.CreateAsset(d,path); AssetDatabase.SaveAssetIfDirty(d); string json = JsonUtility.ToJson(d);
            Undo.RecordObject(d,"Catalog mask test"); d.SetGeometry(new[] { Vector2Int.zero },new Vector2(.5f,.5f)); EditorUtility.SetDirty(d); Undo.FlushUndoRecordObjects();
            Undo.PerformUndo(); Check(JsonUtility.ToJson(d) == json,"Mask Undo lost data"); Undo.PerformRedo(); Check(d.FootprintMask.Count == 1,"Mask Redo failed"); Undo.PerformUndo();
            AssetDatabase.SaveAssetIfDirty(d); Resources.UnloadAsset(d); d=null; var loaded = AssetDatabase.LoadAssetAtPath<SubwaveDefinition>(path);
            Check(JsonUtility.ToJson(loaded) == json && loaded.SourcePrefab != null,"Catalog definition save/load lost data");
        }
        finally { AssetDatabase.DeleteAsset(path); if(d!=null) Object.DestroyImmediate(d); }
    }
    static void Seek(WavePreviewPlayer p, float time)
    { p.Seek(time); for(int i=0;i<2000 && p.IsSeeking;i++)p.Update(0,100); Check(!p.IsSeeking,"Seek timed out"); }
    public static void Preview()
    {
        using var f = new Fixture(); foreach(var s in f.b.Groups[0].subgroups){s.selectionMode=SubwaveSelectionMode.FixedSource;s.fixedSource=f.definitions[0];}
        var host=new GameObject("Catalog preview regression"){hideFlags=HideFlags.HideAndDontSave};
        try
        {
            host.AddComponent<WaveComposition>().Configure(f.Plan()); using var p=new WavePreviewPlayer(host.GetComponent<Wave>(),12,new Vector3(0,-3)); p.SnapshotInterval=.5f;
            p.Play(); Seek(p,1); Check(p.Simulation.ActiveCueCount==1,"Pending source started early"); Seek(p,3); Check(p.Simulation.ActiveCueCount==2,"Delayed source missing");
            Seek(p,7); Check(p.Simulation.ActiveCueCount==3 && p.Simulation.ProjectileCount>0 && p.SnapshotCount>0,"Real duplicate preview did not shoot/snapshot");
            Seek(p,1); Check(p.Simulation.ActiveCueCount==1 && p.RestoredSnapshots>0,"Rewind lost pending schedule"); p.Pause(); int frame=p.CurrentFrame;p.Update(1,100);Check(p.CurrentFrame==frame,"Pause failed");
            p.Stop();Check(p.Simulation==null,"Stop leaked preview");p.Play();Seek(p,7);Check(p.Simulation.ProjectileCount>0,"Replay failed");
        }
        finally{Object.DestroyImmediate(host);}
    }
    public static IEnumerator Runtime()
    {
        using var f=new Fixture(); using var runtime=new FlanksRegression.RuntimeFixture(true);
        foreach(var sub in f.b.Groups[0].subgroups){sub.selectionMode=SubwaveSelectionMode.FixedSource;sub.fixedSource=f.definitions[0];}
        var plan=f.Plan(); Executable(plan); runtime.Start(plan);
        var children=runtime.wave.GetComponentsInChildren<DirectedEnemySubWave>(true);
        Check(children.Length==3 && children[0]!=children[1] && children[0].HasActivated && !children[1].HasActivated,"Instances/delays incorrect");
        yield return new WaitForSeconds(2.3f);Check(children[1].HasActivated && !children[2].HasActivated,"Delayed activation incorrect");
        runtime.wave.StopComposition();yield return null;yield return new WaitForSeconds(4.5f);
        Check(runtime.ProjectileCount==0 && runtime.enemies.enemyList.Count==0,"Stopped pending source fired/leaked");
        foreach(var p in plan.placements)p.startTime=p.interval.min=p.interval.max=0;
        runtime.Start(plan);children=runtime.wave.GetComponentsInChildren<DirectedEnemySubWave>(true);foreach(var c in children)Check(c.HasActivated,"Simultaneous duplicate did not start");
        yield return new WaitForSeconds(7);Check(runtime.ProjectileCount>0,"Real duplicate sources did not shoot");
        foreach(var e in new List<Enemy>(runtime.enemies.enemyList)){e.isDead=true;runtime.enemies.NotifyEnemyDestroyed(e);}
        yield return null;yield return null;Check(runtime.wave==null && runtime.ProjectileCount==0,"Completion leaked composition projectiles");
    }
}

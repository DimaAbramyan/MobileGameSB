using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static class WaveBlueprintRegression
{
    static void Check(bool condition, string reason) { if (!condition) throw new InvalidOperationException(reason); }
    static WaveCompositionField Field => AssetDatabase.LoadAssetAtPath<WaveCompositionField>(WaveBlueprintDemoAssets.Folder + "/ReferenceField.asset");
    static WaveCompositionBlueprint Empty()
    { var blueprint = ScriptableObject.CreateInstance<WaveCompositionBlueprint>(); blueprint.Initialize(Field); return blueprint; }
    static void Valid(WaveCompositionBlueprint blueprint) => Check(blueprint.Validate().Count == 0, string.Join("\n", blueprint.Validate()));
    static void Invalid(WaveCompositionBlueprint blueprint) => Check(blueprint.Validate().Count > 0, "Invalid blueprint accepted");
    public static void MatrixAndCellSerialization()
    {
        var b = Empty(); var restored = Empty();
        try
        {
            Check(b.CellCount == 325 && b.Field.Columns == 13 && b.Field.Rows == 25, "Wrong matrix dimensions");
            for (int i = 0; i < 325; i++) Check(b.GetCell(i).type == WaveBlueprintCellType.Empty, "New cell is not Empty");
            var g = b.AddGroup("Stable group"); b.SetCell(0, WaveBlueprintCellType.Free); b.SetCell(1, WaveBlueprintCellType.Linked, g.id);
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(b), restored);
            Check(restored.GetCell(0).type == WaveBlueprintCellType.Free && restored.GetCell(1).groupId == g.id, "Cells/groups did not roundtrip");
            b.SetCell(1, WaveBlueprintCellType.Empty); Check(string.IsNullOrEmpty(b.GetCell(1).groupId), "Old group membership survived erase");
        }
        finally { Object.DestroyImmediate(b); Object.DestroyImmediate(restored); }
    }
    public static void FourConnectedGroupsAndFreeRegions()
    {
        var b = Empty();
        try
        {
            var g = b.AddGroup("A"); b.SetCell(0, WaveBlueprintCellType.Linked, g.id); b.SetCell(14, WaveBlueprintCellType.Linked, g.id); Invalid(b);
            b.SetCell(1, WaveBlueprintCellType.Linked, g.id); Valid(b);
            b.SetCell(26, WaveBlueprintCellType.Free); b.SetCell(27, WaveBlueprintCellType.Free); b.SetCell(42, WaveBlueprintCellType.Free);
            Check(b.FreeRegions().Count == 2, "Diagonal Free cells were merged");
            string id = b.Groups[0].id; b.RemoveGroup(id); Check(b.GetCell(0).type == WaveBlueprintCellType.Empty && b.Groups.Count == 0, "Group removal left stale cells");
        }
        finally { Object.DestroyImmediate(b); }
    }
    public static void ManualContainmentOverlapAndReserve()
    {
        var b = WaveBlueprintDemoAssets.Manual(Field);
        try
        {
            Valid(b); var plan = WaveBlueprintGenerator.Generate(b, 18); Check(plan.IsValid && plan.placements.Count == 3, "Manual partition failed");
            var g = b.Groups[0]; int covered = 0; foreach (var p in plan.placements) covered += p.cells.Length;
            Check(covered < b.GroupCells(g.id).Count && b.FreeRegions().Count == 0, "Manual reserve escaped its parent group");
            int cell = g.subgroups[0].cells[0]; g.subgroups[1].cells.Add(cell); Invalid(b); g.subgroups[1].cells.Remove(cell);
            g.subgroups[0].cells.Add(0); Invalid(b); g.subgroups[0].cells.Remove(0); Valid(b);
            b.SetCell(cell, WaveBlueprintCellType.Free); Check(!g.subgroups[0].cells.Contains(cell), "Cell reassignment retained subgroup membership");
        }
        finally { Object.DestroyImmediate(b); }
    }
    public static void AutomaticPackingAndSeed()
    {
        var b = WaveBlueprintDemoAssets.Flanks(Field);
        var random = UnityEngine.Random.state;
        try
        {
            string before = JsonUtility.ToJson(b);
            UnityEngine.Random.InitState(91); float expected = UnityEngine.Random.value; UnityEngine.Random.InitState(91);
            var first = WaveBlueprintGenerator.Generate(b, 42); var second = WaveBlueprintGenerator.Generate(b, 42);
            Check(UnityEngine.Random.value == expected, "Generation consumed global Unity Random");
            Check(first.IsValid && first.placements.Count == 3, "Auto partition did not create three placements");
            Check(JsonUtility.ToJson(first) == JsonUtility.ToJson(second), "Identical seed changed result");
            Check(before == JsonUtility.ToJson(b), "Generation mutated blueprint");
            var all = new HashSet<int>();
            foreach (var p in first.placements)
            {
                foreach (int cell in p.cells)
                {
                    Check(all.Add(cell), "Placement overlap");
                    var original = b.GetCell(cell);
                    Check(original.type == WaveBlueprintCellType.Free && p.groupId.StartsWith("free-")
                        || original.type == WaveBlueprintCellType.Linked && original.groupId == p.groupId, "Placement crossed an ownership boundary");
                }
            }
            Check(first.processingOrder[first.processingOrder.Count - 1].StartsWith("free-"), "Free regions ran before Linked groups");
            Check(JsonUtility.ToJson(first) != JsonUtility.ToJson(WaveBlueprintGenerator.Generate(b, 43)), "Changing seed did not change geometry/time");
            first.placements[0].cells[0] = -1; Check(second.placements[0].cells[0] >= 0, "Plans share mutable masks");
        }
        finally { UnityEngine.Random.state = random; Object.DestroyImmediate(b); }
    }
    public static void BoundsAndCoordinates()
    {
        var field = Field;
        Check(Mathf.Abs(field.Bounds.width / field.Bounds.height - 13f / 25f) < .00001f, "Wrong reference aspect");
        Check(Mathf.Abs(field.CellSize - .423111f) < .00001f, "Wrong cell size");
        Check(field.CellCenter(1).x > field.CellCenter(0).x && field.CellCenter(13).y > field.CellCenter(0).y, "Grid axes are incorrect");
        for (int i = 0; i < 325; i++) Check(field.WorldToCell(field.CellCenter(i)) == i, "Grid/world conversion is ambiguous");
        var b = WaveBlueprintDemoAssets.Manual(field, true); var host = new GameObject("Blueprint coordinate fixture");
        try
        {
            var plan = WaveBlueprintGenerator.Generate(b, 2); Check(WaveBlueprintBinding.Validate(plan, true).Count == 0, "Assigned content does not fit test masks");
            var comp = host.AddComponent<WaveComposition>(); comp.Configure(plan);
            Check(comp.TryResolve(null, 0, out var offsets, out string error, host.transform), error);
            for (int i = 0; i < plan.placements.Count; i++)
            {
                var source = plan.placements[i].source.GetComponent<DirectedEnemySubWave>();
                Vector3 center = Vector3.zero; int count = source.GetSimulationEnemyCount();
                for (int enemy = 0; enemy < count; enemy++) center += source.GetSimulationFormationPosition(enemy, host.transform);
                center /= count; Check(Vector3.Distance(center + offsets[i], plan.placements[i].worldPosition) < .0001f, "World anchor binding differs");
            }
        }
        finally { Object.DestroyImmediate(host); Object.DestroyImmediate(b); }
    }
    public static void SpawnIntervalsAndInheritance()
    {
        var b = WaveBlueprintDemoAssets.Manual(Field, true);
        try
        {
            var g = b.Groups[0]; g.subgroups[1].inheritTime = true; g.settings.spawnTime = new WaveBlueprintSpawnRange(7, 7);
            var p = WaveBlueprintGenerator.Generate(b, 99);
            Check(p.placements[0].startTime == 0 && p.placements[1].startTime == 7 && p.placements[2].startTime == 4, "Exact/inherited times differ");
            g.subgroups[0].spawnTime = new WaveBlueprintSpawnRange(1, 2);
            for (int seed = 0; seed < 64; seed++)
            { var plan = WaveBlueprintGenerator.Generate(b, seed); Check(plan.placements[0].startTime >= 1 && plan.placements[0].startTime <= 2, "Time escaped interval"); }
            foreach (var range in new[] { new WaveBlueprintSpawnRange(-1, 2), new WaveBlueprintSpawnRange(3, 2),
                new WaveBlueprintSpawnRange(float.NaN, 2), new WaveBlueprintSpawnRange(0, float.PositiveInfinity) })
            { g.subgroups[0].spawnTime = range; Check(!WaveBlueprintGenerator.Generate(b, 0).IsValid, "Invalid time range accepted"); }
        }
        finally { Object.DestroyImmediate(b); }
    }
    public static void FreeOverridesDoNotMigrateToOtherGeometry()
    {
        var b = Empty();
        try
        {
            WaveBlueprintDemoAssets.PaintRect(b, 0, 0, 3, 3, WaveBlueprintCellType.Free);
            var area = b.FreeRegions()[0]; var settings = new WaveBlueprintFreeOverride { regionId = WaveBlueprintGeometry.RegionId(area), exactCells = new List<int>(area) };
            settings.settings.spawnTime = new WaveBlueprintSpawnRange(8, 8); b.FreeOverrides.Add(settings); Valid(b);
            var plan = WaveBlueprintGenerator.Generate(b, 1); Check(plan.placements[0].startTime == 8, "Free override time ignored");
            b.SetCell(3, WaveBlueprintCellType.Free); Invalid(b);
            b.FreeOverrides.Clear(); Valid(b);
        }
        finally { Object.DestroyImmediate(b); }
    }
    public static void AttemptsAndPartialResultsAreBounded()
    {
        var b = Empty();
        try
        {
            var g = b.AddGroup("Tiny"); b.SetCell(0, WaveBlueprintCellType.Linked, g.id);
            g.settings.maximumAttempts = 1; g.settings.minSubwaves = 1; g.settings.allowPartial = false;
            Check(!WaveBlueprintGenerator.Generate(b, 1).IsValid, "Impossible required placement succeeded");
            g.settings.allowPartial = true; var result = WaveBlueprintGenerator.Generate(b, 1);
            Check(result.IsValid && result.warnings.Count > 0 && result.placements.Count == 0, "Allowed partial result was hidden");
            g.settings.masks.Add(new WaveBlueprintMask { cells = new[] { Vector2Int.zero, Vector2Int.zero } }); Invalid(b);
        }
        finally { Object.DestroyImmediate(b); }
    }
    public static void AssetSaveLoadAndUndo()
    {
        string path = WaveBlueprintDemoAssets.Folder + "/test-" + Guid.NewGuid().ToString("N") + ".asset";
        var b = WaveBlueprintDemoAssets.Manual(Field);
        try
        {
            AssetDatabase.CreateAsset(b, path); AssetDatabase.SaveAssetIfDirty(b);
            string id = b.Id; string serialized = JsonUtility.ToJson(b);
            Undo.RecordObject(b, "Blueprint regression paint"); b.SetCell(0, WaveBlueprintCellType.Free); EditorUtility.SetDirty(b);
            Undo.FlushUndoRecordObjects(); Undo.PerformUndo(); Check(b.GetCell(0).type == WaveBlueprintCellType.Empty, "Undo did not restore cell");
            Undo.PerformRedo(); Check(b.GetCell(0).type == WaveBlueprintCellType.Free, "Redo did not repaint cell");
            Undo.PerformUndo(); AssetDatabase.SaveAssetIfDirty(b); Resources.UnloadAsset(b); b = null;
            var loaded = AssetDatabase.LoadAssetAtPath<WaveCompositionBlueprint>(path);
            Check(loaded.Id == id && JsonUtility.ToJson(loaded) == serialized, "Asset save/load lost blueprint state");
            var duplicate = Object.Instantiate(loaded); duplicate.SetNewIdentity(); Check(duplicate.Id != id, "Duplicated blueprint retained identity"); Object.DestroyImmediate(duplicate);
        }
        finally { AssetDatabase.DeleteAsset(path); if (b != null) Object.DestroyImmediate(b); }
    }
    static void Seek(WavePreviewPlayer player, float time)
    { player.Seek(time); for (int i = 0; i < 2000 && player.IsSeeking; i++) player.Update(0, 100); Check(!player.IsSeeking, "Seek did not finish"); }
    public static void DelayedPreviewTransport()
    {
        var b = WaveBlueprintDemoAssets.Manual(Field, true); var host = new GameObject("Blueprint delayed preview") { hideFlags = HideFlags.HideAndDontSave };
        try
        {
            var plan = WaveBlueprintGenerator.Generate(b, 22); var comp = host.AddComponent<WaveComposition>(); comp.Configure(plan);
            using var player = new WavePreviewPlayer(host.GetComponent<Wave>(), 10, new Vector3(0, -3)); player.SnapshotInterval = .5f;
            player.Play(); Seek(player, 1); Check(player.Simulation.ActiveCueCount == 1, "Delayed cue started early");
            Seek(player, 3); Check(player.Simulation.ActiveCueCount == 2, "Second delayed cue did not start");
            Seek(player, 6); Check(player.Simulation.ActiveCueCount == 3, "Third delayed cue did not start");
            Check(player.SnapshotCount > 0, "Delayed preview has no snapshots");
            Seek(player, 1); Check(player.Simulation.ActiveCueCount == 1 && player.RestoredSnapshots > 0, "Rewind did not restore pending schedule");
            player.Pause(); int frame = player.CurrentFrame; player.Update(1, 100); Check(player.CurrentFrame == frame, "Paused preview advanced");
            player.MaxSpeed = true; player.Play(); player.Update(.5, 100); player.Stop(); Check(player.Simulation == null, "Stop leaked preview");
            player.Play(); Seek(player, 6); Check(player.Simulation.ActiveCueCount == 3 && player.Simulation.ProjectileCount > 0, "Replay did not actually shoot");
        }
        finally { Object.DestroyImmediate(host); Object.DestroyImmediate(b); }
    }
    public static void UnassignedAndOversizedContentCannotRun()
    {
        var b = WaveBlueprintDemoAssets.Manual(Field, true);
        try
        {
            var plan = WaveBlueprintGenerator.Generate(b, 1); plan.placements[0].source = null;
            Check(WaveBlueprintBinding.Validate(plan, true).Count > 0, "Geometry-only slot was executable");
            plan.placements[0].source = WaveBlueprintDemoAssets.Source(0); plan.placements[0].cells = new[] { plan.placements[0].cells[0] };
            Check(WaveBlueprintBinding.Validate(plan, true).Count > 0, "Invalid mask/content accepted");
        }
        finally { Object.DestroyImmediate(b); }
    }
    public static IEnumerator RuntimeDelaysStopCompletionAndReplay()
    {
        using var fixture = new FlanksRegression.RuntimeFixture(true);
        var b = WaveBlueprintDemoAssets.Manual(Field, true);
        try
        {
            var plan = WaveBlueprintGenerator.Generate(b, 123); fixture.Start(plan);
            var children = fixture.wave.GetComponentsInChildren<DirectedEnemySubWave>(true);
            Check(children[0].HasActivated && !children[1].HasActivated && !children[2].HasActivated, "Initial delays ignored");
            Time.timeScale = 0; yield return new WaitForSecondsRealtime(.1f); Check(!children[1].HasActivated, "Paused delayed cue started"); Time.timeScale = 3;
            yield return new WaitForSeconds(2.3f); Check(children[1].HasActivated && !children[2].HasActivated, "Second cue timing differs");
            fixture.wave.StopComposition(); yield return null; yield return new WaitForSeconds(4.5f);
            Check(fixture.ProjectileCount == 0 && fixture.enemies.enemyList.Count == 0, "Pending cue started after Stop or cleanup leaked");
            fixture.Start(plan); yield return new WaitForSeconds(7);
            children = fixture.wave.GetComponentsInChildren<DirectedEnemySubWave>(true);
            foreach (var child in children) Check(child.HasActivated, "Replay retained a pending cue");
            Check(fixture.ProjectileCount > 0, "Delayed runtime attacks emitted no projectiles");
            foreach (var enemy in new List<Enemy>(fixture.enemies.enemyList)) { enemy.isDead = true; fixture.enemies.NotifyEnemyDestroyed(enemy); }
            yield return null; yield return null;
            Check(fixture.wave == null && fixture.ProjectileCount == 0, "Delayed composition did not complete/clean up");
        }
        finally { Object.DestroyImmediate(b); }
    }
}

using UnityEngine;

public static partial class InfiniteModeRegression
{
    public static void OpeningRoutePrecedesFirstBattle()
    {
        using var scene = new GrazingPreview();
        using var f = new Fixture(scene.Create);
        var sector = f.Asset<InfiniteMapConfig>();
        sector.routeCount = 1;
        f.config.sectorConfigurations = new[] { sector };
        var prepare = typeof(InfiniteRunService).GetMethod("TryPrepareOpeningRoute", Fields);
        var plan = typeof(InfiniteRunService).GetMethod("TryPlanOpeningBattle", Fields);
        var activate = typeof(InfiniteRunService).GetMethod("ActivateOpeningBattle", Fields);

        var args = new object[] { 105, f.config.difficulty, null, null };
        Check((bool)prepare.Invoke(f.run, args), (string)args[3]);
        var route = (InfiniteRunState)args[2];
        Check(f.run.Current == null && route.sector != null && route.level == null
            && route.sector.nodes[0].state == InfiniteMapNodeState.Available, "Opening the map started a battle");
        string graph = JsonUtility.ToJson(route.sector);
        var locked = new object[] { route, 1, null, null };
        Check(!(bool)plan.Invoke(f.run, locked) && f.run.Current == null, "A locked node started a battle");

        var start = new object[] { route, 0, null, null };
        Check((bool)plan.Invoke(f.run, start), (string)start[3]);
        var battle = (InfiniteRunState)start[2];
        Check(battle.level.levelIndex == 1 && battle.difficulty.profileId == route.difficulty.profileId
            && battle.level.levelSeed == f.generator.Generate(route.sector.nodes[0].battleSeed, 1, route.difficulty, f.config.catalog).levelSeed,
            "The first battle did not use the selected route and difficulty");
        Check(JsonUtility.ToJson(route.sector) == graph && f.run.Current == null, "Planning mutated the staged route");
        activate.Invoke(f.run, new object[] { battle });
        Check(f.run.Current.phase == InfiniteRunPhase.Playing && f.run.Current.sector.nodes[0].state == InfiniteMapNodeState.Current
            && f.checkpoint.Capture(f.Snapshot()), "The first battle could not be saved using the normal checkpoint path");
    }
}

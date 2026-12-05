using System;
using System.Collections.Generic;

internal static class CompositionInfiniteLevelGenerator
{
    internal const int Version = 1;
    internal const int HistoryLength = 3;

    internal static InfiniteLevelPlan Generate(InfiniteModeConfig config, InfiniteRunState run, InfiniteMapNode node,
        long levelIndex, out List<string> recentBlueprintIds)
    {
        if (run.sector == null || node == null)
            throw new ArgumentException("Procedural Infinite generation requires a battle node on a sector map.");
        long completedBattles = levelIndex - 1;
        if (config.budgetGrowthPerBattle > 0
            && completedBattles > (int.MaxValue - (long)config.initialBudget) / config.budgetGrowthPerBattle)
            throw new ArgumentException("The Infinite base budget exceeds the supported integer range.");
        int baseBudget = checked((int)(config.initialBudget + completedBattles * config.budgetGrowthPerBattle));
        int waveCount = config.waveCountSettings.Calculate(run.sector, node);
        var random = new InfiniteRandomStream(unchecked((uint)node.battleSeed ^ (ulong)levelIndex * 0xD6E8FEB86659FD93UL
            ^ 0x434F4D504F534501UL));
        int levelSeed = unchecked((int)random.Next());
        var parameters = run.sector.generationParameters;
        bool hard = node.battle.isHard;
        var budgets = WaveBudgetGenerator.GenerateForBattle(config.difficultyCurveCatalog, baseBudget, waveCount, levelSeed,
            parameters?.budgetMultiplier ?? config.budgetMultiplier,
            hard ? config.hardBattleBudgetMultiplier : config.normalBattleBudgetMultiplier,
            parameters?.budgetSpread ?? config.budgetSpread);
        if (!budgets.IsValid) throw new InvalidOperationException(budgets.Error);

        var plan = new InfiniteLevelPlan
        {
            levelIndex = levelIndex, levelSeed = levelSeed, generatorVersion = run.generatorVersion,
            compositionVersion = Version, baseBudget = baseBudget, threatBudget = baseBudget,
            difficultyCurveId = budgets.Curve.Id, isHardBattle = hard
        };
        var catalog = config.compositionBlueprintCatalog;
        var history = new List<WaveCompositionBlueprint>(HistoryLength);
        if (run.recentBlueprintIds != null)
            for (int i = 0; i < Math.Min(HistoryLength, run.recentBlueprintIds.Count); i++)
                history.Add(catalog.Find(run.recentBlueprintIds[i]));
        recentBlueprintIds = run.recentBlueprintIds != null ? new List<string>(run.recentBlueprintIds) : new List<string>();

        var repetition = new WaveContentRepetition(config.SubwaveRepetitionMultiplier, config.MaskRepetitionMultiplier);
        for (int i = 0; i < waveCount; i++)
        {
            int seed = unchecked((int)random.Next());
            int budget = budgets.Budgets[i];
            var selected = catalog.Generate(budget, seed, history, requireExecutable: true, repetition: repetition);
            if (!selected.IsValid)
            {
                var details = new List<string>();
                foreach (var candidate in selected.Candidates)
                    if (candidate.Failure != null) details.Add($"{candidate.Blueprint.name}: {candidate.Failure}");
                string causes = details.Count > 0 ? " " + string.Join(" | ", details) : "";
                throw new InvalidOperationException($"Infinite wave {i + 1}/{waveCount} (budget {budget}): {selected.Error}{causes}");
            }
            plan.waves.Add(new InfinitePlannedWave
            {
                seed = selected.Plan.seed, composition = InfiniteCompositionWavePlan.Capture(selected.Plan, seed)
            });
            repetition.Record(selected.Plan);
            history.Insert(0, selected.Blueprint);
            if (history.Count > HistoryLength) history.RemoveAt(HistoryLength);
            recentBlueprintIds.Insert(0, selected.Blueprint.Id);
            if (recentBlueprintIds.Count > HistoryLength) recentBlueprintIds.RemoveRange(HistoryLength, recentBlueprintIds.Count - HistoryLength);
        }
        return plan;
    }
}

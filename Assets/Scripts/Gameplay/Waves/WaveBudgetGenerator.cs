using System;
using System.Collections.Generic;

public static class WaveBudgetGenerator
{
    public sealed class Result
    {
        public WaveDifficultyCurveCatalog.Entry Curve { get; }
        public double Amplitude { get; }
        public IReadOnlyList<int> Budgets { get; }
        public IReadOnlyList<double> BudgetsBeforeSpread { get; }
        public IReadOnlyList<double> CurveBudgets { get; }
        public IReadOnlyList<double> Deviations { get; }
        public string Error { get; }
        public bool IsValid => Error == null;

        internal Result(string error)
        {
            Error = error;
            Budgets = Array.Empty<int>();
            BudgetsBeforeSpread = Array.Empty<double>();
            CurveBudgets = Array.Empty<double>();
            Deviations = Array.Empty<double>();
        }

        internal Result(WaveDifficultyCurveCatalog.Entry curve, double amplitude, int[] budgets,
            double[] budgetsBeforeSpread, double[] deviations, double[] curveBudgets)
        {
            Curve = curve;
            Amplitude = amplitude;
            Budgets = Array.AsReadOnly(budgets);
            BudgetsBeforeSpread = Array.AsReadOnly(budgetsBeforeSpread);
            Deviations = Array.AsReadOnly(deviations);
            CurveBudgets = Array.AsReadOnly(curveBudgets);
        }
    }

    public static Result Generate(WaveDifficultyCurveCatalog catalog, int baseBudget, int waveCount, int seed) =>
        Generate(catalog, baseBudget, waveCount, seed, 1f);

    public static Result Generate(WaveDifficultyCurveCatalog catalog, int baseBudget, int waveCount, int seed,
        float budgetMultiplier) => Generate(catalog, baseBudget, waveCount, seed, budgetMultiplier, catalog?.BudgetSpread ?? 0f);

    public static Result Generate(WaveDifficultyCurveCatalog catalog, int baseBudget, int waveCount, int seed,
        float budgetMultiplier, float budgetSpread)
        => Generate(catalog, baseBudget, waveCount, seed, budgetMultiplier, budgetSpread, null);

    public static Result GenerateForBattle(WaveDifficultyCurveCatalog catalog, int baseBudget, int waveCount, int seed,
        float sectorMultiplier, float battleMultiplier, float budgetSpread)
        => Generate(catalog, baseBudget, waveCount, seed, sectorMultiplier, budgetSpread, battleMultiplier);

    private static Result Generate(WaveDifficultyCurveCatalog catalog, int baseBudget, int waveCount, int seed,
        float budgetMultiplier, float budgetSpread, float? battleMultiplier)
    {
        if (catalog == null) return new Result("Assign a Difficulty Curve Catalog.");
        if (baseBudget < 0 || waveCount < 1)
            return new Result("Base Budget must be nonnegative and Wave Count must be at least 1.");
        if (!IsNonnegative(catalog.CurveAmplitudeFactor) || !IsNonnegative(catalog.MinimumCurveAmplitude))
            return new Result("Set finite, nonnegative amplitude settings.");
        if (!IsNonnegative(budgetMultiplier) || !IsNonnegative(budgetSpread))
            return new Result("Set finite, nonnegative Budget Multiplier and Budget Spread values.");
        if (battleMultiplier.HasValue && !IsNonnegative(battleMultiplier.Value))
            return new Result("Set a finite, nonnegative Battle Budget Multiplier.");

        double totalWeight = 0;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in catalog.Entries)
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.Id) || !ids.Add(entry.Id))
                return new Result("Every difficulty curve must have a unique, nonempty ID.");
            if (!IsNonnegative(entry.SelectionWeight))
                return new Result($"Curve '{entry.Id}' has an invalid Selection Weight.");
            if (entry.SelectionWeight == 0) continue;
            if (entry.Curve == null || entry.Curve.length == 0)
                return new Result($"Curve '{entry.Id}' must have at least one key.");
            totalWeight += entry.SelectionWeight;
        }
        if (totalWeight == 0) return new Result("No difficulty curve has a positive Selection Weight.");

        double roll = new Random(seed).NextDouble() * totalWeight;
        WaveDifficultyCurveCatalog.Entry selected = null;
        foreach (var entry in catalog.Entries)
        {
            if (entry.SelectionWeight == 0) continue;
            selected = entry;
            roll -= entry.SelectionWeight;
            if (roll < 0) break;
        }

        double amplitude = Math.Max(catalog.MinimumCurveAmplitude, baseBudget * catalog.CurveAmplitudeFactor);
        if (!double.IsFinite(amplitude)) return new Result("Calculated amplitude is too large.");
        double scaledBase = baseBudget * (double)budgetMultiplier;
        double spread = budgetSpread;
        // Keep curve selection and wave deviations on separate deterministic streams.
        var spreadRandom = new Random(seed ^ unchecked((int)0x9E3779B9u));
        var budgets = new int[waveCount];
        var budgetsBeforeSpread = new double[waveCount];
        var curveBudgets = new double[waveCount];
        var deviations = new double[waveCount];
        for (int i = 0; i < waveCount; i++)
        {
            float progress = waveCount == 1 ? 0f : (float)i / (waveCount - 1);
            float adjustment = selected.Curve.Evaluate(progress);
            if (!float.IsFinite(adjustment))
                return new Result($"Curve '{selected.Id}' evaluates to a nonfinite value at wave {i + 1}.");

            double curveAdjustment = adjustment * amplitude;
            curveBudgets[i] = baseBudget + curveAdjustment;
            budgetsBeforeSpread[i] = battleMultiplier.HasValue
                ? curveBudgets[i] * budgetMultiplier * battleMultiplier.Value
                : scaledBase + curveAdjustment;
            deviations[i] = spread == 0 ? 0 : (spreadRandom.NextDouble() - .5d) * spread;
            double budget = Math.Round(budgetsBeforeSpread[i] + deviations[i]);
            if (budget > int.MaxValue)
                return new Result($"Budget for wave {i + 1} exceeds {int.MaxValue}.");
            budgets[i] = (int)Math.Max(1, budget);
        }

        return new Result(selected, amplitude, budgets, budgetsBeforeSpread, deviations, curveBudgets);
    }

    private static bool IsNonnegative(float value) => float.IsFinite(value) && value >= 0f;
}

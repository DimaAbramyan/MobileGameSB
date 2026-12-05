using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName = "Waves/Composition Blueprint Catalog")]
public sealed class WaveCompositionBlueprintCatalog : ScriptableObject
{
    [SerializeField] private List<WaveCompositionBlueprint> entries = new();
    [SerializeField, Range(.0001f, 1f)] private float edgeWeightMultiplier = .2f;
    [SerializeField, Range(.0001f, 1f)] private float previousWaveMultiplier = .1f;
    [SerializeField, Range(.0001f, 1f)] private float twoWavesAgoMultiplier = .4f;
    [SerializeField, Range(.0001f, 1f)] private float threeWavesAgoMultiplier = .7f;

    public sealed class Candidate
    {
        public WaveCompositionBlueprint Blueprint { get; }
        public double BaseWeight { get; }
        public double Weight { get; }
        public double InitialProbability { get; internal set; }
        public int Attempt { get; internal set; }
        public string Failure { get; internal set; }

        internal Candidate(WaveCompositionBlueprint blueprint, double weight)
        {
            Blueprint = blueprint;
            BaseWeight = blueprint.SelectionWeight;
            Weight = weight;
        }
    }

    public sealed class Result
    {
        public IReadOnlyList<Candidate> Candidates { get; }
        public WaveCompositionBlueprint Blueprint { get; internal set; }
        public WaveBlueprintPlan Plan { get; internal set; }
        public string Error { get; internal set; }
        public bool IsValid => Plan != null;

        internal Result(List<Candidate> candidates) => Candidates = candidates.AsReadOnly();
    }

    // History is newest first. Null slots still count as elapsed waves.
    public Result Generate(int budget, int seed, IReadOnlyList<WaveCompositionBlueprint> history = null) =>
        Generate(budget, seed, history, requireExecutable: false);

    internal Result Generate(int budget, int seed, IReadOnlyList<WaveCompositionBlueprint> history, bool requireExecutable,
        WaveContentRepetition repetition = null)
    {
        var candidates = new List<Candidate>();
        var result = new Result(candidates);
        var seen = new HashSet<WaveCompositionBlueprint>();
        double totalWeight = 0;
        foreach (var blueprint in entries)
        {
            if (blueprint == null || !seen.Add(blueprint) || !blueprint.BudgetEnabled
                || !(blueprint.SelectionWeight > 0f) || blueprint.ValidateBudget(budget) != null
                || blueprint.Validate().Count != 0)
                continue;

            double weight = CalculateWeight(blueprint, budget, history);
            candidates.Add(new Candidate(blueprint, weight));
            totalWeight += weight;
        }

        if (candidates.Count == 0)
        {
            result.Error = $"No valid budget-enabled Blueprint with positive weight covers budget {budget}.";
            return result;
        }

        foreach (var candidate in candidates)
            candidate.InitialProbability = candidate.Weight / totalWeight;

        var remaining = new List<Candidate>(candidates);
        var random = new System.Random(seed);
        while (remaining.Count > 0)
        {
            double roll = random.NextDouble() * totalWeight;
            int index = 0;
            for (; index < remaining.Count - 1; index++)
            {
                roll -= remaining[index].Weight;
                if (roll < 0) break;
            }

            var candidate = remaining[index];
            candidate.Attempt = candidates.Count - remaining.Count + 1;
            var plan = WaveBlueprintGenerator.Generate(candidate.Blueprint, seed, budget, repetition);
            if (plan.IsValid && requireExecutable)
                plan.errors.AddRange(WaveBlueprintBinding.Validate(plan, true));
            if (plan.IsValid)
            {
                result.Blueprint = candidate.Blueprint;
                result.Plan = plan;
                return result;
            }

            candidate.Failure = string.Join("\n", plan.errors);
            remaining.RemoveAt(index);
            // Re-sum to preserve small weights when a much larger candidate is removed.
            totalWeight = 0;
            foreach (var entry in remaining) totalWeight += entry.Weight;
        }

        result.Error = $"None of the {candidates.Count} matching Blueprints generated a valid composition for budget {budget}.";
        return result;
    }

    internal WaveCompositionBlueprint Find(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        foreach (var blueprint in entries)
            if (blueprint != null && blueprint.Id == id) return blueprint;
        return null;
    }

    internal bool ValidateIdentities(out string reason)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var seen = new HashSet<WaveCompositionBlueprint>();
        foreach (var blueprint in entries)
        {
            if (blueprint == null || !seen.Add(blueprint) || string.IsNullOrWhiteSpace(blueprint.Id)) continue;
            if (!ids.Add(blueprint.Id))
            { reason = "Duplicate Composition Blueprint ID: " + blueprint.Id; return false; }
        }
        reason = null;
        return true;
    }

    private double CalculateWeight(WaveCompositionBlueprint blueprint, int budget,
        IReadOnlyList<WaveCompositionBlueprint> history)
    {
        double halfRange = (blueprint.MaxBudget - blueprint.MinBudget) / 2d;
        double edge = PositiveMultiplier(edgeWeightMultiplier, .2f);
        double proximity = halfRange == 0 ? 1 : 1 - Math.Abs(budget - (blueprint.MinBudget + halfRange)) / halfRange;
        double weight = blueprint.SelectionWeight * (edge + (1 - edge) * proximity);
        if (history == null) return weight;

        for (int i = 0; i < Math.Min(3, history.Count); i++)
        {
            if (history[i] != blueprint) continue;
            return weight * (i switch
            {
                0 => PositiveMultiplier(previousWaveMultiplier, .1f),
                1 => PositiveMultiplier(twoWavesAgoMultiplier, .4f),
                _ => PositiveMultiplier(threeWavesAgoMultiplier, .7f)
            });
        }
        return weight;
    }

    private static float PositiveMultiplier(float value, float fallback) =>
        float.IsFinite(value) ? Mathf.Clamp(value, .0001f, 1f) : fallback;
}

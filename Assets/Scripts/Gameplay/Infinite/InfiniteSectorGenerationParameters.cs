using System;
using System.Collections.Generic;
using UnityEngine;

public enum InfiniteSectorParameter { NodeWeight, EventWeight, AnomalyWeight, AnomalyPresetWeight, BudgetMultiplier, BudgetSpread }

[Serializable]
public struct InfiniteSectorModifier
{
    public InfiniteSectorParameter parameter;
    public InfiniteMapNodeType nodeType;
    [Tooltip("Stable event, anomaly or generation preset ID.")]
    public string contentId;
    [Tooltip("Multiplier for weights and Budget Multiplier. Signed increment for Budget Spread.")]
    public float value;

    internal bool IsValid => float.IsFinite(value) && (parameter switch
    {
        InfiniteSectorParameter.NodeWeight => value >= 0 && Enum.IsDefined(typeof(InfiniteMapNodeType), nodeType),
        InfiniteSectorParameter.EventWeight or InfiniteSectorParameter.AnomalyWeight or InfiniteSectorParameter.AnomalyPresetWeight
            => value >= 0 && !string.IsNullOrWhiteSpace(contentId),
        InfiniteSectorParameter.BudgetMultiplier => value >= 0,
        InfiniteSectorParameter.BudgetSpread => true,
        _ => false
    });
}

[Serializable]
public sealed class InfiniteSectorGenerationParameters
{
    [Serializable]
    public struct Weight
    {
        public InfiniteSectorParameter parameter;
        public string id;
        public InfiniteMapNodeType nodeType;
        public double original, effective;
    }

    public const int MaximumModifiers = 256;
    public float originalBudgetMultiplier, originalBudgetSpread, budgetMultiplier, budgetSpread;
    public List<InfiniteSectorModifier> modifiers = new();
    public List<Weight> weights = new();
    public List<string> diagnostics = new();

    public static InfiniteSectorGenerationParameters Resolve(InfiniteMapConfig map, InfiniteEventCatalog events,
        float multiplier, float spread, IReadOnlyList<InfiniteSectorModifier> pending)
    {
        var result = new InfiniteSectorGenerationParameters { originalBudgetMultiplier = multiplier, originalBudgetSpread = spread };
        if (!ValidNumber(multiplier) || !ValidNumber(spread) || !ValidateModifiers(pending))
            throw new ArgumentException("Invalid sector generation parameters or modifiers.");
        if (pending != null)
        {
            result.modifiers.AddRange(pending);
            result.modifiers.Sort((a, b) =>
            {
                int order = a.parameter.CompareTo(b.parameter);
                if (order != 0) return order;
                order = a.nodeType.CompareTo(b.nodeType);
                if (order != 0) return order;
                order = StringComparer.Ordinal.Compare(a.contentId, b.contentId);
                return order != 0 ? order : a.value.CompareTo(b.value);
            });
        }
        result.budgetMultiplier = (float)result.Apply(InfiniteSectorParameter.BudgetMultiplier, multiplier);
        result.budgetSpread = (float)result.Apply(InfiniteSectorParameter.BudgetSpread, spread);
        if (map?.nodeTypes != null)
            foreach (var rule in map.nodeTypes)
                if (rule != null) result.AddWeight(InfiniteSectorParameter.NodeWeight, null, rule.Enabled ? rule.weight : 0d, rule.type);
        if (events?.events != null)
            foreach (var item in events.events)
                if (item != null) result.AddWeight(InfiniteSectorParameter.EventWeight, item.id, 1d);
        var anomalies = map?.anomalyCatalog;
        if (anomalies?.definitions != null)
            foreach (var item in anomalies.definitions)
                if (item != null) result.AddWeight(InfiniteSectorParameter.AnomalyWeight, item.stableId, 1d);
        if (anomalies?.generationPresets != null)
            foreach (var preset in anomalies.generationPresets)
                if (preset != null) result.AddWeight(InfiniteSectorParameter.AnomalyPresetWeight, preset.stableId, preset.weight);
        foreach (var modifier in result.modifiers)
        {
            if (modifier.parameter is InfiniteSectorParameter.BudgetMultiplier or InfiniteSectorParameter.BudgetSpread) continue;
            if (!result.weights.Exists(weight => Matches(modifier, weight.parameter, weight.id, weight.nodeType)))
                result.ReportOnce($"No {modifier.parameter} target '{(modifier.parameter == InfiniteSectorParameter.NodeWeight ? modifier.nodeType.ToString() : modifier.contentId)}' in this sector's catalogs.");
        }
        return result;
    }

    internal double GetWeight(InfiniteSectorParameter parameter, double original, string id = null, InfiniteMapNodeType type = default)
    {
        foreach (var entry in weights)
            if (entry.parameter == parameter && (parameter == InfiniteSectorParameter.NodeWeight ? entry.nodeType == type : entry.id == id))
                return entry.effective;
        return original;
    }

    internal void ReportOnce(string message)
    {
        if (!diagnostics.Contains(message)) diagnostics.Add(message);
    }

    internal bool IsValid() => ValidNumber(originalBudgetMultiplier) && ValidNumber(originalBudgetSpread)
        && ValidNumber(budgetMultiplier) && ValidNumber(budgetSpread) && ValidateModifiers(modifiers)
        && weights != null && weights.TrueForAll(w => ValidNumber(w.original) && ValidNumber(w.effective)) && diagnostics != null;

    internal static bool ValidateModifiers(IReadOnlyList<InfiniteSectorModifier> items)
    {
        if (items == null) return true;
        if (items.Count > MaximumModifiers) return false;
        foreach (var item in items) if (!item.IsValid) return false;
        return true;
    }

    private static bool ValidNumber(double value) => double.IsFinite(value) && value >= 0 && value <= float.MaxValue;

    private void AddWeight(InfiniteSectorParameter parameter, string id, double original, InfiniteMapNodeType type = default)
        => weights.Add(new Weight { parameter = parameter, id = id, nodeType = type, original = original,
            effective = Apply(parameter, original, id, type) });

    private double Apply(InfiniteSectorParameter parameter, double original, string id = null, InfiniteMapNodeType type = default)
    {
        var values = new List<float>();
        foreach (var modifier in modifiers)
            if (Matches(modifier, parameter, id, type)) values.Add(modifier.value);
        if (values.Count == 0) return original;
        bool additive = parameter == InfiniteSectorParameter.BudgetSpread;
        if (!additive && (original == 0 || values.Contains(0))) return 0;
        double result = original;
        foreach (float value in values) result = additive ? result + value : result * value;
        if (!additive && (!double.IsFinite(result) || result == 0))
        {
            double log = Math.Log(original);
            foreach (float value in values) log += Math.Log(value);
            result = Math.Exp(log);
        }
        if (result > float.MaxValue) ReportOnce($"A {parameter} result was clamped to the supported numeric range.");
        return Math.Clamp(result, 0d, float.MaxValue);
    }

    private static bool Matches(InfiniteSectorModifier modifier, InfiniteSectorParameter parameter, string id, InfiniteMapNodeType type)
        => modifier.parameter == parameter && (parameter switch
        {
            InfiniteSectorParameter.NodeWeight => modifier.nodeType == type,
            InfiniteSectorParameter.EventWeight or InfiniteSectorParameter.AnomalyWeight or InfiniteSectorParameter.AnomalyPresetWeight
                => modifier.contentId == id,
            _ => true
        });
}

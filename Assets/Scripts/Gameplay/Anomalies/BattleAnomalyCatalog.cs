using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName = "Infinite/Anomaly Catalog")]
public sealed class BattleAnomalyCatalog : ScriptableObject
{
    public BattleAnomalyDefinition[] definitions = Array.Empty<BattleAnomalyDefinition>();
    public BattleAnomalyPreset[] testPresets = Array.Empty<BattleAnomalyPreset>();
    public BattleAnomalyPreset[] generationPresets = Array.Empty<BattleAnomalyPreset>();

    public BattleAnomalyPlan Generate(int seed, int maximum) => Generate(seed, maximum, null);

    internal BattleAnomalyPlan Generate(int seed, int maximum, InfiniteSectorGenerationParameters parameters)
    {
        var candidates = new List<BattleAnomalyDefinition>(definitions);
        var known = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in candidates)
            if (item == null || !known.Add(item.stableId) || !BattleAnomalyPlan.ValidId(item.stableId)
                || item.settings?.IsValid != true)
                throw new ArgumentException("Anomaly catalog contains a missing, duplicate or invalid definition.");
        candidates.Sort((a, b) => StringComparer.Ordinal.Compare(a.stableId, b.stableId));
        if (maximum > 0 && (generationPresets?.Length > 0
            || parameters != null && candidates.Exists(item => Weight(item) != 1d)))
        {
            var result = GenerateWeighted(seed, Mathf.Clamp(maximum, 0, BattleAnomalyPlan.MaximumCount), candidates, parameters);
            if (result != null) return result;
            parameters?.ReportOnce("Anomaly weights exhausted for this battle; original definition weights used.");
        }
        var selected = new List<BattleAnomalyDefinition>(BattleAnomalyPlan.MaximumCount);
        int counter = 0;
        while (candidates.Count > 0 && selected.Count < Mathf.Clamp(maximum, 0, BattleAnomalyPlan.MaximumCount))
        {
            int index = (int)(BattleAnomalyRandom.Next(seed, ref counter) % (uint)candidates.Count);
            var item = candidates[index];
            candidates.RemoveAt(index);
            if (selected.TrueForAll(other => BattleAnomalyPlan.Compatible(item, other))) selected.Add(item);
        }
        return BattleAnomalyPlan.Create(seed, selected);

        double Weight(BattleAnomalyDefinition item) =>
            parameters?.GetWeight(InfiniteSectorParameter.AnomalyWeight, 1d, item.stableId) ?? 1d;
    }

    private BattleAnomalyPlan GenerateWeighted(int seed, int maximum, List<BattleAnomalyDefinition> definitions,
        InfiniteSectorGenerationParameters parameters)
    {
        var choices = new List<(BattleAnomalyDefinition[] items, double weight)>();
        foreach (var item in definitions)
            if (Weight(item) > 0d) choices.Add((new[] { item }, Weight(item)));
        var presets = new List<BattleAnomalyPreset>(generationPresets ?? Array.Empty<BattleAnomalyPreset>());
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var preset in presets)
        {
            if (preset == null || !BattleAnomalyPlan.ValidId(preset.stableId) || !ids.Add(preset.stableId)
                || !float.IsFinite(preset.weight) || preset.weight < 0 || preset.definitions == null || preset.definitions.Length == 0
                || Array.Exists(preset.definitions, item => !definitions.Contains(item)))
                throw new ArgumentException("Invalid anomaly generation preset or unavailable member.");
            if (preset.definitions.Length > BattleAnomalyPlan.MaximumCount)
                throw new ArgumentException("Anomaly generation preset is too large.");
            for (int i = 0; i < preset.definitions.Length; i++)
                for (int j = 0; j < i; j++)
                    if (!BattleAnomalyPlan.Compatible(preset.definitions[i], preset.definitions[j]))
                        throw new ArgumentException($"Incompatible members in anomaly generation preset '{preset.stableId}'.");
        }
        presets.Sort((a, b) => StringComparer.Ordinal.Compare(a.stableId, b.stableId));
        foreach (var preset in presets)
        {
            double weight = parameters?.GetWeight(InfiniteSectorParameter.AnomalyPresetWeight, preset.weight, preset.stableId) ?? preset.weight;
            if (weight > 0d && preset.definitions.Length <= maximum && Array.TrueForAll(preset.definitions, item => Weight(item) > 0d))
                choices.Add((preset.definitions, weight));
        }
        if (choices.Count == 0) return null;

        var selected = new List<BattleAnomalyDefinition>(maximum);
        int counter = 0;
        while (selected.Count < maximum)
        {
            double total = 0;
            foreach (var choice in choices)
                if (Fits(choice.items)) total += choice.weight;
            if (total == 0d) break;
            double roll = BattleAnomalyRandom.Next(seed, ref counter) * (1d / 4294967296d) * total;
            BattleAnomalyDefinition[] picked = null;
            foreach (var choice in choices)
            {
                if (!Fits(choice.items)) continue;
                picked = choice.items;
                if ((roll -= choice.weight) < 0d) break;
            }
            selected.AddRange(picked);
        }
        return BattleAnomalyPlan.Create(seed, selected);

        bool Fits(BattleAnomalyDefinition[] items) => items.Length <= maximum - selected.Count
            && Array.TrueForAll(items, item => selected.TrueForAll(other => BattleAnomalyPlan.Compatible(item, other)));
        double Weight(BattleAnomalyDefinition item) =>
            parameters?.GetWeight(InfiniteSectorParameter.AnomalyWeight, 1d, item.stableId) ?? 1d;
    }
}

[Serializable]
public sealed class BattleAnomalyPreset
{
    public string label;
    public string stableId;
    [Min(0f)] public float weight = 1f;
    public BattleAnomalyDefinition[] definitions = Array.Empty<BattleAnomalyDefinition>();
}

[Serializable]
public sealed class BattleAnomalyPlan
{
    public const int MaximumCount = 16;
    public int seed;
    public Entry[] entries = Array.Empty<Entry>();
    public bool HasAnomalies => entries != null && entries.Length > 0;

    [Serializable]
    public sealed class Entry
    {
        public string id;
        public BattleAnomalySettings settings;
    }

    public BattleAnomalySettings Find(BattleAnomalyKind kind)
    {
        if (entries == null) return null;
        foreach (var entry in entries)
            if (entry.settings.kind == kind) return entry.settings;
        return null;
    }

    public static BattleAnomalyPlan Create(int seed, IReadOnlyList<BattleAnomalyDefinition> definitions)
    {
        if (definitions.Count > MaximumCount) throw new ArgumentException("Too many anomalies.");
        var plan = new BattleAnomalyPlan { seed = seed, entries = new Entry[definitions.Count] };
        for (int index = 0; index < definitions.Count; index++)
        {
            var item = definitions[index];
            if (item == null || !ValidId(item.stableId) || item.settings?.IsValid != true)
                throw new ArgumentException("Missing or invalid anomaly definition.");
            for (int previous = 0; previous < index; previous++)
                if (!Compatible(item, definitions[previous]))
                    throw new ArgumentException($"Incompatible anomalies: {item.stableId} and {definitions[previous].stableId}.");
            var settings = JsonUtility.FromJson<BattleAnomalySettings>(JsonUtility.ToJson(item.settings));
            plan.entries[index] = new Entry { id = item.stableId, settings = settings };
        }
        Array.Sort(plan.entries, (a, b) => StringComparer.Ordinal.Compare(a.id, b.id));
        return plan;
    }

    internal bool Matches(BattleAnomalyPlan other) => ReferenceEquals(this, other)
        || other != null && JsonUtility.ToJson(this) == JsonUtility.ToJson(other);

    public bool IsValid()
    {
        if (entries == null || entries.Length > MaximumCount) return false;
        int kinds = 0;
        string previous = null;
        foreach (var entry in entries)
        {
            if (entry == null || !ValidId(entry.id) || entry.settings?.IsValid != true
                || previous != null && StringComparer.Ordinal.Compare(previous, entry.id) >= 0) return false;
            int bit = 1 << (int)entry.settings.kind;
            if ((kinds & bit) != 0 || (kinds & IncompatibleKinds(entry.settings.kind)) != 0) return false;
            kinds |= bit;
            previous = entry.id;
        }
        return true;
    }

    internal static bool ValidId(string id)
    {
        if (string.IsNullOrEmpty(id) || id.Length > 64) return false;
        foreach (char c in id)
            if (!(c is >= 'a' and <= 'z' || c is >= '0' and <= '9' || c == '-' || c == '.')) return false;
        return true;
    }

    internal static bool Compatible(BattleAnomalyDefinition a, BattleAnomalyDefinition b) =>
        a.stableId != b.stableId && a.settings.kind != b.settings.kind
        && (IncompatibleKinds(a.settings.kind) & (1 << (int)b.settings.kind)) == 0
        && (a.incompatibleIds == null || Array.IndexOf(a.incompatibleIds, b.stableId) < 0)
        && (b.incompatibleIds == null || Array.IndexOf(b.incompatibleIds, a.stableId) < 0);

    private static int IncompatibleKinds(BattleAnomalyKind kind) => kind switch
    {
        BattleAnomalyKind.EnergyDepletion => 1 << (int)BattleAnomalyKind.EnergyOversaturation,
        BattleAnomalyKind.EnergyOversaturation => 1 << (int)BattleAnomalyKind.EnergyDepletion,
        _ => 0
    };
}

internal static class BattleAnomalyRandom
{
    internal static uint Next(int seed, ref int counter)
    {
        unchecked
        {
            uint value = (uint)seed + (uint)++counter * 0x9E3779B9u;
            value = (value ^ (value >> 16)) * 0x85EBCA6Bu;
            value = (value ^ (value >> 13)) * 0xC2B2AE35u;
            return value ^ (value >> 16);
        }
    }

    internal static float Unit(int seed, ref int counter) => (Next(seed, ref counter) >> 8) * (1f / 16777216f);
}

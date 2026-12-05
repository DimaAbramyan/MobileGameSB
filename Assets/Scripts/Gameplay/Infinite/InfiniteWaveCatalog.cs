using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class InfiniteWaveTemplate
{
    public string id;
    [Min(1), Tooltip("Increment when changing the meaning/content of a saved template.")]
    public int version = 1;
    public bool enabled = true;
    public GameObject prefab;
    [Tooltip("Optional Catalog-mode matrix. Assign a prefab with an enabled Wave Composition to execute it.")]
    public WaveCompositionBlueprint blueprint;
    [Min(0)] public float weight = 1;
    [Min(0)] public float minimumThreat;
    public InfiniteMechanics mechanics = InfiniteMechanics.Basic;
    [Min(0)] public int complexity;
    [Min(0), Tooltip("0 = not classified yet; future authoring can specify a real upper bound.")]
    public int concurrentThreats;
    public WaveMetalDropSettings metalDrops;
    public MetalPickup metalPickupPrefab;

    internal bool HasPlayableSource(out string reason)
    {
        reason = null;
        if (blueprint != null)
        {
            if (blueprint.SourceMode != WaveBlueprintSourceMode.Catalog
                || prefab == null || !prefab.TryGetComponent(out WaveComposition composition) || !composition.enabled)
                reason = "Matrix template requires a Catalog-mode Blueprint and an enabled Wave Composition on its prefab: " + id;
        }
        else if (prefab == null || (prefab.GetComponent<IWaveEncounter>() == null && prefab.GetComponent<InfoAboutSubWave>() == null))
            reason = "Infinite template requires an existing Wave/InfoAboutSubWave encounter: " + id;
        return reason == null;
    }
}

[CreateAssetMenu(menuName = "Game/Infinite/Wave Catalog")]
public sealed class InfiniteWaveCatalog : ScriptableObject
{
    public string id;
    [Min(1)] public int version = 1;
    public List<InfiniteWaveTemplate> templates = new();

    public bool Validate(out string reason)
    {
        reason = null;
        if (string.IsNullOrWhiteSpace(id) || version < 1 || templates == null)
        { reason = "Infinite catalog requires an ID, version and template list."; return false; }
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in templates)
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.id) || !ids.Add(entry.id) || entry.version < 1)
            { reason = "Infinite catalog has missing/duplicate template IDs or invalid versions."; return false; }
            if (!float.IsFinite(entry.weight) || entry.weight < 0 || !float.IsFinite(entry.minimumThreat)
                || entry.minimumThreat < 0 || entry.complexity < 0 || entry.concurrentThreats < 0)
            { reason = "Infinite template has invalid weights or constraints: " + entry.id; return false; }
            if (entry.enabled && entry.weight > 0 && !entry.HasPlayableSource(out reason)) return false;
        }
        return true;
    }

    public InfiniteWaveTemplate Find(string templateId)
    {
        if (templates == null) return null;
        foreach (var entry in templates) if (entry != null && entry.id == templateId) return entry;
        return null;
    }

    public bool TryResolve(InfiniteLevelPlan plan, out List<GameObject> waves, out string reason)
    {
        waves = null;
        if (!Validate(out reason)) return false;
        if (plan == null || plan.catalogId != id || plan.waves == null || plan.waves.Count < 4 || plan.waves.Count > 7)
        { reason = "Saved Infinite level plan is invalid or belongs to another catalog."; return false; }
        var result = new List<GameObject>(plan.waves.Count);
        foreach (var wave in plan.waves)
        {
            var entry = wave != null ? Find(wave.templateId) : null;
            // Weight/enabled changes never reroll an already saved plan. Missing/revised content must be resolved explicitly.
            if (entry == null || entry.version != wave.templateVersion)
            { reason = "Saved Infinite template is missing or incompatible: " + wave?.templateId; return false; }
            if (!entry.HasPlayableSource(out reason)) return false;
            result.Add(entry.prefab);
        }
        waves = result;
        return true;
    }
}

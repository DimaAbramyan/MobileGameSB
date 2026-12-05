using System;
using System.Collections.Generic;
using UnityEngine;

public interface IInfiniteWaveSource
{
    bool TryResolve(InfiniteLevelPlan plan, out List<GameObject> waves, out string reason);
    void ConfigureInstance(GameObject instance, InfiniteLevelPlan plan, int waveIndex);
}

public sealed class TemplateInfiniteWaveSource : IInfiniteWaveSource
{
    private readonly InfiniteModeConfig config;
    public TemplateInfiniteWaveSource(InfiniteModeConfig config) { this.config = config; }
    public bool TryResolve(InfiniteLevelPlan plan, out List<GameObject> waves, out string reason)
    {
        waves = null;
        reason = "Infinite wave source is not configured.";
        if (config != null && plan != null && plan.compositionVersion != 0)
            return TryResolveComposition(plan, out waves, out reason);
        if (config == null || config.catalog == null || !config.catalog.TryResolve(plan, out waves, out reason)) return false;
        foreach (var wave in plan.waves)
        {
            var template = config.catalog.Find(wave.templateId);
            if (template.blueprint == null) continue;
            var matrixPlan = WaveBlueprintGenerator.Generate(template.blueprint, wave.seed);
            var errors = WaveBlueprintBinding.Validate(matrixPlan, true);
            if (errors.Count == 0) continue;
            reason = $"{template.blueprint.name} (seed {wave.seed}): {string.Join(" | ", errors)}";
            if (matrixPlan.warnings.Count > 0) reason += " | " + string.Join(" | ", matrixPlan.warnings);
            waves = null;
            return false;
        }
        return true;
    }
    public void ConfigureInstance(GameObject instance, InfiniteLevelPlan plan, int waveIndex)
    {
        var wave = plan.waves[waveIndex];
        if (plan.compositionVersion != 0)
        {
            if (!wave.composition.TryResolve(config.compositionBlueprintCatalog, out var slots, out string reason))
                throw new InvalidOperationException(reason);
            instance.GetComponent<WaveComposition>().ConfigureSaved(slots, wave.seed);
            return;
        }
        var template = config.catalog.Find(wave.templateId);
        if (template.blueprint != null)
            instance.GetComponent<WaveComposition>().Configure(WaveBlueprintGenerator.Generate(template.blueprint, wave.seed));
        instance.GetComponent<Wave>()?.ConfigureMetalDrops(template.metalDrops, template.metalPickupPrefab);
    }

    private bool TryResolveComposition(InfiniteLevelPlan plan, out List<GameObject> waves, out string reason)
    {
        waves = null;
        reason = "Saved procedural Infinite battle plan is invalid or incompatible.";
        if (plan.compositionVersion != CompositionInfiniteLevelGenerator.Version || plan.baseBudget < 0
            || string.IsNullOrWhiteSpace(plan.difficultyCurveId) || plan.waves == null || plan.waves.Count == 0)
            return false;
        if (config.compositionBlueprintCatalog == null)
        { reason = "Assign the saved battle's Composition Blueprint Catalog."; return false; }
        if (!config.compositionBlueprintCatalog.ValidateIdentities(out reason)) return false;
        if (!config.ValidateCompositionWavePrefab(out reason)) return false;

        var result = new List<GameObject>(plan.waves.Count);
        for (int i = 0; i < plan.waves.Count; i++)
        {
            var wave = plan.waves[i]?.composition;
            string problem = "Missing saved composition.";
            if (wave == null || !wave.TryResolve(config.compositionBlueprintCatalog, out _, out problem))
            { reason = $"Infinite wave {i + 1}/{plan.waves.Count} (budget {wave?.budget}): {problem}"; return false; }
            result.Add(config.compositionWavePrefab);
        }
        waves = result;
        return true;
    }
}

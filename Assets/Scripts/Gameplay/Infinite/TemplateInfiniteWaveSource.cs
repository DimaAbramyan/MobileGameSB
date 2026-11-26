using System.Collections.Generic;
using UnityEngine;

// A future source can materialize formations/attack definitions without replacing
// WaveManager or the checkpoint lifecycle.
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
        return config != null && config.catalog != null && config.catalog.TryResolve(plan, out waves, out reason);
    }
    public void ConfigureInstance(GameObject instance, InfiniteLevelPlan plan, int waveIndex)
    {
        var template = config.catalog.Find(plan.waves[waveIndex].templateId);
        instance.GetComponent<Wave>()?.ConfigureMetalDrops(template.metalDrops, template.metalPickupPrefab);
    }
}

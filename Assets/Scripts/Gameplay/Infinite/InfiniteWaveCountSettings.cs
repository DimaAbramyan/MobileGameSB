using System;
using UnityEngine;

[Serializable]
public sealed class InfiniteWaveCountSettings
{
    [Min(1)] public int initialWaveCount = 4;
    [Min(0f)] public float sectorWaveGrowth = 3f;
    [Min(0f)] public float waveGrowthPerSector = .5f;
    [Min(1)] public int maximumWaveCount = 10;

    internal bool IsValid => initialWaveCount > 0 && maximumWaveCount > 0
        && float.IsFinite(sectorWaveGrowth) && sectorWaveGrowth >= 0
        && float.IsFinite(waveGrowthPerSector) && waveGrowthPerSector >= 0;

    public int Calculate(long sectorNumber, double sectorProgress)
    {
        long completedSectors = Math.Max(1L, sectorNumber) - 1;
        double progress = double.IsNaN(sectorProgress) ? 0d : Math.Clamp(sectorProgress, 0d, 1d);
        double count = initialWaveCount + completedSectors * (double)waveGrowthPerSector + progress * sectorWaveGrowth;
        double rounded = Math.Round(count, MidpointRounding.AwayFromZero);
        return (int)Math.Clamp(rounded, 1d, Math.Max(1, maximumWaveCount));
    }

    public int Calculate(InfiniteMapGraph graph, InfiniteMapNode node)
    {
        if (graph == null) throw new ArgumentNullException(nameof(graph));
        if (node == null) throw new ArgumentNullException(nameof(node));
        if (node.type != InfiniteMapNodeType.Battle)
            throw new ArgumentException("Wave count requires a battle node.", nameof(node));

        double progress = (double)node.layer / Math.Max(1, graph.layerCount - 1);
        return Calculate(graph.sectorIndex, progress);
    }
}

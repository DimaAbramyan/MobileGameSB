using System;
using System.Collections.Generic;

public interface IInfiniteLevelGenerator
{
    int Version { get; }
    InfiniteLevelPlan Generate(int runSeed, long levelIndex, InfiniteDifficultyContext difficulty, InfiniteWaveCatalog catalog);
}

// Versioned, local integer PRNG. Does not depend on Unity Random, string.GetHashCode or prior generated levels.
public sealed class TemplateInfiniteLevelGenerator : IInfiniteLevelGenerator
{
    public int Version => 1;
    public InfiniteLevelPlan Generate(int runSeed, long levelIndex, InfiniteDifficultyContext difficulty, InfiniteWaveCatalog catalog)
    {
        if (levelIndex < 1 || difficulty == null || !difficulty.IsValid)
            throw new ArgumentException("Infinite generation requires a positive level index and valid difficulty context.");
        string reason = null;
        if (catalog == null || !catalog.Validate(out reason))
            throw new ArgumentException(catalog == null ? "Infinite catalog is missing." : reason);
        double threat = difficulty.ThreatAt(levelIndex);
        if (!double.IsFinite(threat) || threat > float.MaxValue) throw new ArgumentException("Infinite threat budget overflow.");
        var available = new List<InfiniteWaveTemplate>();
        foreach (var entry in catalog.templates)
            if (entry.enabled && entry.weight > 0 && entry.minimumThreat <= threat
                && (entry.mechanics & ~difficulty.allowedMechanics) == 0
                && entry.complexity <= difficulty.encounterComplexity
                && entry.concurrentThreats <= difficulty.maxConcurrentThreats)
                available.Add(entry);
        if (available.Count == 0) throw new InvalidOperationException("No explicitly allowed Infinite templates match this difficulty.");
        // Reordering catalog rows does not alter the sequence.
        available.Sort((a, b) => StringComparer.Ordinal.Compare(a.id, b.id));
        var random = new InfiniteRandomStream(unchecked((ulong)(uint)runSeed ^ ((ulong)levelIndex * 0xD6E8FEB86659FD93UL) ^ (ulong)Version));
        int levelSeed = unchecked((int)random.Next());
        int count = 4 + (int)(random.Next() % 4);
        var plan = new InfiniteLevelPlan { levelIndex = levelIndex, levelSeed = levelSeed,
            generatorVersion = Version, catalogId = catalog.id, catalogVersion = catalog.version, threatBudget = threat };
        string previous = null;
        for (int i = 0; i < count; i++)
        {
            double total = 0;
            foreach (var entry in available) if (available.Count == 1 || entry.id != previous) total += entry.weight;
            double pick = random.Unit() * total;
            InfiniteWaveTemplate selected = null;
            foreach (var entry in available)
            {
                if (available.Count > 1 && entry.id == previous) continue;
                selected = entry;
                pick -= entry.weight;
                if (pick < 0) break;
            }
            plan.waves.Add(new InfinitePlannedWave { templateId = selected.id, templateVersion = selected.version,
                seed = unchecked((int)random.Next()) });
            previous = selected.id;
        }
        return plan;
    }
}

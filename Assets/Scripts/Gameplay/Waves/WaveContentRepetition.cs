using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class WaveContentRepetition
{
    private readonly Dictionary<string, int> subwaves = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> masks = new(StringComparer.Ordinal);
    private readonly Dictionary<SubwaveDefinition, string> maskIds = new();
    private readonly HashSet<WaveBlueprintPlan> recorded = new();
    public float SubwaveMultiplier { get; }
    public float MaskMultiplier { get; }
    internal bool Enabled => SubwaveMultiplier < 1f || MaskMultiplier < 1f;
    internal bool HasUsage => subwaves.Count != 0 || masks.Count != 0;

    public WaveContentRepetition(float subwaveMultiplier = .5f, float maskMultiplier = .5f)
    {
        if (!IsValidMultiplier(subwaveMultiplier) || !IsValidMultiplier(maskMultiplier))
            throw new ArgumentOutOfRangeException(nameof(subwaveMultiplier), "Repetition multipliers must be in (0, 1].");
        SubwaveMultiplier = subwaveMultiplier;
        MaskMultiplier = maskMultiplier;
    }

    public static bool IsValidMultiplier(float value) => value > 0f && value <= 1f;
    public int SubwaveUses(string id) => Uses(subwaves, id);
    public int MaskUses(string id) => Uses(masks, id);
    public static double EffectiveWeight(double weight, float multiplier, int count) => weight * Math.Pow(multiplier, count);

    public void Record(WaveBlueprintPlan plan)
    {
        if (plan?.IsValid != true || !recorded.Add(plan)) return;
        foreach (var placement in plan.placements)
        {
            if (!string.IsNullOrEmpty(placement.sourceContentId))
                subwaves[placement.sourceContentId] = SubwaveUses(placement.sourceContentId) + 1;
            if (!string.IsNullOrEmpty(placement.maskId))
                masks[placement.maskId] = MaskUses(placement.maskId) + 1;
        }
    }

    public string MaskId(SubwaveDefinition definition)
    {
        if (maskIds.TryGetValue(definition, out var key)) return key;
        var footprint = definition.FootprintMask;
        // Canonicalise translation and all eight orthogonal transforms of the authored cells.
        var cells = new Vector2Int[footprint.Count];
        string best = null;
        for (int transform = 0; transform < 8; transform++)
        {
            var orientation = new WaveBlueprintOrientation { rotation = (WaveBlueprintRotation)(transform & 3), mirrorX = transform >= 4 };
            int minX = int.MaxValue, minY = int.MaxValue;
            for (int i = 0; i < cells.Length; i++)
            {
                cells[i] = Vector2Int.RoundToInt(orientation.Apply((Vector2)footprint[i]));
                minX = Math.Min(minX, cells[i].x);
                minY = Math.Min(minY, cells[i].y);
            }
            Array.Sort(cells, (a, b) => a.x == b.x ? a.y.CompareTo(b.y) : a.x.CompareTo(b.x));
            var text = new System.Text.StringBuilder();
            foreach (var cell in cells) text.Append(cell.x - minX).Append(',').Append(cell.y - minY).Append(';');
            string candidate = text.ToString();
            if (best == null || string.CompareOrdinal(candidate, best) < 0) best = candidate;
        }
        maskIds.Add(definition, best);
        return best;
    }

    private static int Uses(Dictionary<string, int> counts, string id) =>
        id != null && counts.TryGetValue(id, out int count) ? count : 0;
}

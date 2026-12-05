using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName = "Game/Infinite/Event Catalog")]
public sealed class InfiniteEventCatalog : ScriptableObject
{
    public InfiniteEventView eventPrefab;
    public InfiniteEventDefinition[] events = Array.Empty<InfiniteEventDefinition>();

    internal bool Validate(out string reason)
    {
        reason = "Assign an Infinite event prefab and at least one event with unique IDs and valid stages.";
        if (eventPrefab == null || !eventPrefab.IsConfigured || events == null || events.Length == 0) return false;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var definition in events)
            if (definition == null || !definition.IsValid() || !ids.Add(definition.id)) return false;
        reason = null;
        return true;
    }

    internal InfiniteEventDefinition Find(string id) =>
        events == null ? null : Array.Find(events, definition => definition != null && definition.id == id);

    internal InfiniteMapEventData Pick(int sectorSeed, int nodeId, InfiniteSectorGenerationParameters parameters = null)
        => PickAvailable(sectorSeed, nodeId, parameters, null, null);

    internal InfiniteMapEventData PickAvailable(int sectorSeed, int nodeId, InfiniteSectorGenerationParameters parameters,
        IReadOnlyList<InfiniteEventUsage> history, Dictionary<string, int> reserved)
    {
        var eligible = new List<InfiniteEventDefinition>();
        foreach (var item in events ?? Array.Empty<InfiniteEventDefinition>())
            if (item != null && Remaining(item, history, reserved) > 0) eligible.Add(item);
        if (eligible.Count == 0) return null;
        var random = new InfiniteRandomStream(unchecked((uint)sectorSeed ^ ((ulong)nodeId << 32) ^ 0x4556454E544D4150UL));
        int seed = unchecked((int)random.Next());
        int index = PickIndex(ref random, parameters, eligible);
        return new InfiniteMapEventData { seed = seed, eventId = eligible[index].id };
    }

    internal static int Remaining(InfiniteEventDefinition item, IReadOnlyList<InfiniteEventUsage> history,
        Dictionary<string, int> reserved = null)
    {
        if (item.maxOccurrencesPerRun == 0) return int.MaxValue;
        int used = InfiniteEventUsage.Count(history, item.id);
        if (reserved != null && reserved.TryGetValue(item.id, out int held))
            return (int)Math.Max(0L, (long)item.maxOccurrencesPerRun - used - held);
        return Math.Max(0, item.maxOccurrencesPerRun - used);
    }

    private int PickIndex(ref InfiniteRandomStream random, InfiniteSectorGenerationParameters parameters,
        IReadOnlyList<InfiniteEventDefinition> pool)
    {
        if (parameters == null) return (int)(random.Next() % (ulong)pool.Count);
        double GetWeight(int index) => parameters.GetWeight(InfiniteSectorParameter.EventWeight, 1d, pool[index].id);
        double first = GetWeight(0), total = first;
        bool uniform = true;
        for (int i = 1; i < pool.Count; i++)
        {
            double weight = GetWeight(i);
            total += weight;
            uniform &= weight == first;
        }
        if (total == 0d) parameters.ReportOnce("All event weights are zero; uniform catalog selection used.");
        if (uniform) return (int)(random.Next() % (ulong)pool.Count);
        double roll = random.Unit() * total;
        int selected = 0;
        for (int i = 0; i < pool.Count; i++)
        {
            double weight = GetWeight(i);
            if (weight == 0d) continue;
            selected = i;
            if ((roll -= weight) < 0d) break;
        }
        return selected;
    }
}

[Serializable]
public sealed class InfiniteEventUsage
{
    public string eventId;
    public int count;

    internal static int Count(IReadOnlyList<InfiniteEventUsage> history, string id)
    {
        if (history != null)
            foreach (var item in history)
                if (item != null && item.eventId == id) return item.count;
        return 0;
    }
}

[Serializable]
public sealed class InfiniteEventState
{
    public int nodeId;
    public string stageId;
    public List<InfiniteEventVisit> visits = new();
    public List<InfiniteEventVariable> variables = new();
    public int Revision => visits.Count - 1;

    internal void Enter(string id)
    {
        stageId = id;
        visits.Add(new InfiniteEventVisit { stageId = id, choiceIndex = -1 });
    }

    internal bool IsValid(InfiniteEventDefinition definition)
    {
        if (definition == null || visits == null || visits.Count == 0 || variables == null) return false;
        string next = definition.initialStageId;
        for (int i = 0; i < visits.Count; i++)
        {
            var visit = visits[i];
            if (visit == null || visit.stageId != next) return false;
            var stage = definition.FindStage(next);
            if (stage == null) return false;
            if (i == visits.Count - 1) return visit.choiceIndex == -1 && stageId == next;
            if ((uint)visit.choiceIndex >= (uint)stage.choices.Length) return false;
            next = stage.choices[visit.choiceIndex].nextStageId;
        }
        return false;
    }
}

[Serializable]
public sealed class InfiniteEventVisit
{
    public string stageId;
    public int choiceIndex;
}

[Serializable]
public sealed class InfiniteEventVariable
{
    public string id;
    public int value;
}

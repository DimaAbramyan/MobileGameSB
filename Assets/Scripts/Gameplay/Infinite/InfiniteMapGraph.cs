using System;

// Zero is the legacy type for maps serialized before node types were introduced.
public enum InfiniteMapNodeType { Battle = 0, Event = 1, Merchant = 2, Portal = 3 }

public enum InfiniteMapNodeState
{
    Unavailable,
    Available,
    Current,
    Completed
}

[Serializable]
public sealed class InfiniteMapNode
{
    public int id;
    public int layer;
    // Zero-based logical lane, including gaps in a layer.
    public int position;
    public int[] outgoingIds = Array.Empty<int>();
    public InfiniteMapNodeType type;
    public InfiniteMapNodeState state;
    public bool portalInfluenced;
    public int portalAnomalyRoll;
    [UnityEngine.SerializeReference] public InfiniteMapBattleData battle;
    [UnityEngine.SerializeReference] public InfiniteMapEventData eventData;

    public int battleSeed => battle?.seed ?? 0;
    public float battleBudget => battle?.budget ?? 0f;
    public InfiniteDifficultyProfile difficulty => battle?.difficulty;
    public BattleAnomalyPlan anomalyPlan => battle?.anomalyPlan;
    public InfiniteMapReward reward => battle?.reward;
}

[Serializable]
public sealed class InfiniteMapBattleData
{
    public int seed;
    public bool isHard;
    public float budget;
    public InfiniteDifficultyProfile difficulty;
    [UnityEngine.SerializeReference] public BattleAnomalyPlan anomalyPlan;
    [UnityEngine.SerializeReference] public InfiniteMapReward reward;
}

[Serializable]
public sealed class InfiniteMapEventData
{
    public string eventId;
    public int seed;
}

public enum InfiniteMapRewardType
{
    Resources,
    RunBuff,
    Blueprint
}

[Serializable]
public sealed class InfiniteMapReward
{
    public InfiniteMapRewardType type;
    public ContentRarity rarity;
    public ResourceSaveData resources;
    public string runBuffId;
    public CraftContentDefinition blueprint;
}

[Serializable]
public sealed class InfiniteMapGraph
{
    public int seed;
    public long sectorIndex;
    public int layerCount;
    [NonSerialized] public int constraintAttempts;
    [NonSerialized] public System.Collections.Generic.List<string> constraintExclusions;
    public System.Collections.Generic.List<string> eventDiagnostics = new();
    [UnityEngine.SerializeReference] public InfiniteSectorGenerationParameters generationParameters;
    // IDs are zero-based indices, ordered by layer and then position.
    public InfiniteMapNode[] nodes;
    // Zero preserves the original, strictly forward save format.
    public int routePosition, pendingArrival;
    public bool portalSelecting;
    public int portalTarget;
    internal InfiniteMapNode CurrentPortal =>
        Array.Find(nodes, node => node.type == InfiniteMapNodeType.Portal && node.state == InfiniteMapNodeState.Current);
    internal InfiniteMapNode CurrentMerchant =>
        Array.Find(nodes, node => node.type == InfiniteMapNodeType.Merchant && node.state == InfiniteMapNodeState.Current);

    public bool TryGetAvailable(int id, out InfiniteMapNode node)
    {
        node = (uint)id < (uint)nodes.Length ? nodes[id] : null;
        return node?.state == InfiniteMapNodeState.Available;
    }

    internal void BeginVisit(InfiniteMapNode node)
    {
        foreach (var alternative in nodes)
            if (alternative.state == InfiniteMapNodeState.Available)
                alternative.state = InfiniteMapNodeState.Unavailable;
        node.state = InfiniteMapNodeState.Current;
        if (routePosition != 0) routePosition = node.id + 1;
        pendingArrival = 0;
    }

    internal void CompleteVisit()
    {
        var node = Array.Find(nodes, item => item.state == InfiniteMapNodeState.Current);
        if (node == null) return;
        node.state = InfiniteMapNodeState.Completed;
        portalSelecting = false;
        portalTarget = 0;
        OpenOutgoing(node);
    }

    public bool CanTeleportTo(int id) => id > 0 && id < nodes.Length - 1
        && nodes[id].state is InfiniteMapNodeState.Unavailable or InfiniteMapNodeState.Available
        && nodes[id].type is InfiniteMapNodeType.Battle or InfiniteMapNodeType.Event or InfiniteMapNodeType.Merchant;

    // The calling activity commits this graph and its own state together.
    public bool TryTeleport(int destination)
    {
        var current = Array.Find(nodes, node => node.state == InfiniteMapNodeState.Current);
        if (current == null || !CanTeleportTo(destination)) return false;
        CompleteVisit();
        foreach (var node in nodes)
            if (node.state == InfiniteMapNodeState.Available) node.state = InfiniteMapNodeState.Unavailable;
        routePosition = pendingArrival = destination + 1;
        nodes[destination].state = InfiniteMapNodeState.Available;
        return true;
    }

    internal bool CanTransit(int id) => routePosition > 0 && pendingArrival == 0 && (uint)id < (uint)nodes.Length
        && nodes[id].state == InfiniteMapNodeState.Completed && nodes[routePosition - 1].state == InfiniteMapNodeState.Completed
        && Array.IndexOf(nodes[routePosition - 1].outgoingIds, id) >= 0;

    internal bool TryTransit(int id)
    {
        if (!CanTransit(id)) return false;
        routePosition = id + 1;
        OpenOutgoing(nodes[id]);
        return true;
    }

    private void OpenOutgoing(InfiniteMapNode position)
    {
        foreach (var node in nodes)
            if (node.state != InfiniteMapNodeState.Completed)
                node.state = Array.IndexOf(position.outgoingIds, node.id) >= 0
                    ? InfiniteMapNodeState.Available : InfiniteMapNodeState.Unavailable;
    }

    internal void ApplyNavigation(InfiniteMapGraph source)
    {
        routePosition = source.routePosition;
        pendingArrival = source.pendingArrival;
        portalSelecting = source.portalSelecting;
        portalTarget = source.portalTarget;
    }

    internal bool IsValid(bool battleActive, int eventNodeId = -1)
    {
        if (sectorIndex < 1 || generationParameters?.IsValid() == false || layerCount is < 2 or > 66 || nodes == null
            || nodes.Length < layerCount || nodes.Length > 2050 || routePosition < 0 || routePosition > nodes.Length
            || pendingArrival < 0 || pendingArrival > nodes.Length || pendingArrival != 0 && pendingArrival != routePosition
            || portalTarget < 0 || portalTarget > nodes.Length) return false;
        var reachable = new bool[nodes.Length];
        reachable[0] = true;
        InfiniteMapNode lastVisited = null;
        InfiniteMapNode active = null;
        for (int id = 0; id < nodes.Length; id++)
        {
            var node = nodes[id];
            if (node == null || node.id != id || !reachable[id] || node.layer < 0 || node.layer >= layerCount
                || node.position is < 0 or > 31 || node.outgoingIds == null
                || !Enum.IsDefined(typeof(InfiniteMapNodeState), node.state)) return false;
            bool endpoint = id == 0 || id == nodes.Length - 1;
            if ((node.layer == 0 || node.layer == layerCount - 1) != endpoint) return false;
            bool validContent = node.type switch
            {
                InfiniteMapNodeType.Battle => node.battle != null && node.eventData == null,
                InfiniteMapNodeType.Event => !endpoint && node.battle == null && !string.IsNullOrWhiteSpace(node.eventData?.eventId),
                InfiniteMapNodeType.Merchant or InfiniteMapNodeType.Portal => !endpoint && node.battle == null && node.eventData == null,
                _ => false
            };
            if (!validContent) return false;
            if (node.state is InfiniteMapNodeState.Current or InfiniteMapNodeState.Completed)
            {
                if (routePosition == 0 && (lastVisited == null ? id != 0 : lastVisited.state != InfiniteMapNodeState.Completed
                    || Array.IndexOf(lastVisited.outgoingIds, id) < 0)) return false;
                if (node.state == InfiniteMapNodeState.Current)
                {
                    if (active != null || (battleActive ? node.type != InfiniteMapNodeType.Battle
                        : eventNodeId >= 0 ? node.type != InfiniteMapNodeType.Event || node.id != eventNodeId
                        : node.type is not (InfiniteMapNodeType.Merchant or InfiniteMapNodeType.Portal))) return false;
                    active = node;
                }
                lastVisited = node;
            }
            bool finish = id == nodes.Length - 1;
            if (finish ? node.outgoingIds.Length != 0 : node.outgoingIds.Length is < 1 or > 3) return false;
            int previous = id;
            foreach (int target in node.outgoingIds)
            {
                if (target <= previous || target >= nodes.Length || nodes[target] == null
                    || nodes[target].layer != node.layer + 1
                    || Math.Abs(nodes[target].position - node.position) > 1) return false;
                reachable[target] = true;
                previous = target;
            }
        }
        if ((battleActive || eventNodeId >= 0) && active == null || portalSelecting && active?.type != InfiniteMapNodeType.Portal) return false;
        if (portalTarget != 0 && (!portalSelecting || !CanTeleportTo(portalTarget - 1))) return false;
        var position = routePosition == 0 ? lastVisited : nodes[routePosition - 1];
        if (routePosition != 0 && (nodes[0].state != InfiniteMapNodeState.Completed
            || (active != null ? active != position || pendingArrival != 0
                : pendingArrival != 0 ? !CanTeleportTo(position.id) || position.state != InfiniteMapNodeState.Available
                : position.state != InfiniteMapNodeState.Completed))) return false;
        foreach (var node in nodes)
        {
            bool available = active == null && (pendingArrival != 0 ? node.id + 1 == pendingArrival
                : node.state != InfiniteMapNodeState.Completed && (position == null ? node.id == 0
                : Array.IndexOf(position.outgoingIds, node.id) >= 0));
            if (available != (node.state == InfiniteMapNodeState.Available)) return false;
        }
        return true;
    }
}

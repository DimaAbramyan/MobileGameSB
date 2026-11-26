using System;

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
    public int battleSeed;
    public float battleBudget;
    public InfiniteDifficultyProfile difficulty;
    public BattleAnomalyPlan anomalyPlan;
    public InfiniteMapReward reward;
    public InfiniteMapNodeState state;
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
    public int layerCount;
    // IDs are zero-based indices, ordered by layer and then position.
    public InfiniteMapNode[] nodes;
}

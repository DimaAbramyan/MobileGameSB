using System;

public static class InfiniteMapGenerator
{
    private const int MaximumAttempts = 64;
    private const int Left = 1, Straight = 2, Right = 4;

    public static InfiniteMapGraph Generate(InfiniteMapConfig config, int seed) => Generate(config, seed, null, null);

    public static InfiniteMapGraph Generate(InfiniteMapConfig config, int seed, ActiveAbility first, ActiveAbility second)
        => Generate(config, seed, first, second, null);

    public static InfiniteMapGraph Generate(InfiniteMapConfig config, int seed, ActiveAbility first, ActiveAbility second,
        RunBuffState runBuffs)
    {
        if (config == null) throw new ArgumentNullException(nameof(config));
        if (!config.TryValidate(out string reason)) throw new ArgumentException(reason, nameof(config));
        var graph = GenerateTopology(config, seed);
        if (config.combatLayerCount > 0) InfiniteMapContentGenerator.Populate(graph, config, first, second, runBuffs);
        return graph;
    }

    public static InfiniteMapGraph GenerateTopology(InfiniteMapConfig config, int seed)
    {
        if (config == null) throw new ArgumentNullException(nameof(config));
        if (!config.TryValidateTopology(out string reason)) throw new ArgumentException(reason, nameof(config));

        var topology = new InfiniteRandomStream(unchecked((uint)seed) ^ 0x4D4150544F504F4CUL);
        var battles = new InfiniteRandomStream(unchecked((uint)seed) ^ 0x4D4150424154544CUL);
        int width = config.gridWidth, layers = config.TotalLayers;
        int center = (width - 1) / 2;
        int target = Math.Min(config.minimumIndependentLayers, config.combatLayerCount);
        if (config.routeCount == 1 || width == 1) target = 0;

        var grid = new byte[layers, width];
        var best = new byte[layers, width];
        var reachable = new bool[layers, width];
        var laneLengths = new int[layers, width];
        int bestLength = -1;
        for (int attempt = 0; attempt < MaximumAttempts; attempt++)
        {
            Array.Clear(grid, 0, grid.Length);
            for (int route = 0; route < config.routeCount; route++)
                TraceRoute(grid, reachable, center, config, ref topology);

            int length = target == 0 ? 0 : LongestLane(grid, laneLengths);
            if (length > bestLength)
            {
                (best, grid) = (grid, best);
                bestLength = length;
            }
            if (bestLength >= target) break;
        }
        return BuildGraph(best, center, seed, ref battles);
    }

    private static void TraceRoute(byte[,] edges, bool[,] reachable, int center,
        InfiniteMapConfig config, ref InfiniteRandomStream random)
    {
        int last = edges.GetLength(0) - 1, width = edges.GetLength(1);
        reachable[last, center] = true;
        // Only choose steps from which the finish is still reachable without crossing.
        for (int layer = last - 1; layer >= 0; layer--)
        for (int column = 0; column < width; column++)
            reachable[layer, column] = LegalMoves(edges, reachable, layer, column, width) != 0;

        int position = center;
        for (int layer = 0; layer < last; layer++)
        {
            int moves = LegalMoves(edges, reachable, layer, position, width);
            int direction = PickMove(moves, config, ref random);
            edges[layer, position] |= (byte)(MoveBit(direction));
            position += direction;
        }
    }

    private static int LegalMoves(byte[,] edges, bool[,] reachable, int layer, int column, int width)
    {
        int next = layer + 1;
        int moves = reachable[next, column] ? Straight : 0;
        // Adjacent diagonal swaps are the only possible crossings with unit steps.
        if (column > 0 && reachable[next, column - 1] && (edges[layer, column - 1] & Right) == 0)
            moves |= Left;
        if (column + 1 < width && reachable[next, column + 1] && (edges[layer, column + 1] & Left) == 0)
            moves |= Right;
        return moves;
    }

    private static int PickMove(int moves, InfiniteMapConfig config, ref InfiniteRandomStream random)
    {
        if (moves == 0) throw new InvalidOperationException("Route lost its path to Finish.");
        double left = (moves & Left) != 0 ? config.leftWeight : 0d;
        double straight = (moves & Straight) != 0 ? config.straightWeight : 0d;
        double right = (moves & Right) != 0 ? config.rightWeight : 0d;
        if (left + straight + right == 0d)
        {
            left = (moves & Left) != 0 ? 1d : 0d;
            straight = (moves & Straight) != 0 ? 1d : 0d;
            right = (moves & Right) != 0 ? 1d : 0d;
        }
        double roll = random.Unit() * (left + straight + right);
        return roll < left ? -1 : roll < left + straight ? 0 : 1;
    }

    private static int LongestLane(byte[,] edges, int[,] lengths)
    {
        Array.Clear(lengths, 0, lengths.Length);
        int longest = 0, width = edges.GetLength(1);
        for (int layer = 1; layer < edges.GetLength(0) - 1; layer++)
        {
            int occupied = 0;
            for (int column = 0; column < width; column++)
                if (edges[layer, column] != 0) occupied++;
            if (occupied < 2) continue;
            for (int column = 0; column < width; column++)
            {
                if (edges[layer, column] is not (Left or Straight or Right)) continue;
                int previous = layer - 1, count = 0, source = column;
                for (int offset = -1; offset <= 1; offset++)
                {
                    int neighbor = column + offset;
                    if ((uint)neighbor >= (uint)width
                        || (edges[previous, neighbor] & MoveBit(-offset)) == 0) continue;
                    source = neighbor;
                    count++;
                }
                if (count != 1) continue;
                int length = lengths[layer, column] = lengths[previous, source] + 1;
                longest = Math.Max(longest, length);
            }
        }
        return longest;
    }

    private static InfiniteMapGraph BuildGraph(byte[,] edges, int center, int seed, ref InfiniteRandomStream battles)
    {
        int layers = edges.GetLength(0), width = edges.GetLength(1);
        var ids = new int[layers, width];
        int count = 0;
        for (int layer = 0; layer < layers - 1; layer++)
        for (int column = 0; column < width; column++)
            if (edges[layer, column] != 0) ids[layer, column] = count++;
        ids[layers - 1, center] = count++;

        var nodes = new InfiniteMapNode[count];
        for (int layer = 0; layer < layers; layer++)
        for (int column = 0; column < width; column++)
        {
            int moves = edges[layer, column];
            bool finish = layer == layers - 1 && column == center;
            if (moves == 0 && !finish) continue;
            int id = ids[layer, column];
            var outgoing = finish ? Array.Empty<int>() : new int[(moves & 1) + ((moves >> 1) & 1) + (moves >> 2)];
            int next = 0;
            for (int direction = -1; direction <= 1; direction++)
                if ((moves & MoveBit(direction)) != 0)
                    outgoing[next++] = ids[layer + 1, column + direction];
            nodes[id] = new InfiniteMapNode
            {
                id = id, layer = layer, position = column, outgoingIds = outgoing,
                battleSeed = unchecked((int)battles.Next()),
                state = id == 0 ? InfiniteMapNodeState.Available : InfiniteMapNodeState.Unavailable
            };
        }
        return new InfiniteMapGraph { seed = seed, layerCount = layers, nodes = nodes };
    }

    private static int MoveBit(int direction) => 1 << (direction + 1);
}

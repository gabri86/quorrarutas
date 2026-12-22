namespace QuorraRutas.Web.Trips;

/// <summary>
/// Finds the order that visits every stop at the lowest cost. Costs may differ by direction (one-way streets).
/// Exact up to <see cref="ExactLimit"/> stops; above that, a repeatable search that is close to the best.
/// </summary>
public static class RouteOptimizer
{
    public const int ExactLimit = 16;

    /// <param name="start">Cost from the starting point to each stop.</param>
    /// <param name="between">Cost from one stop (row) to another (column).</param>
    /// <param name="end">Cost from each stop to the finish; zeros if it may end anywhere.</param>
    public static int[] Solve(long[] start, long[,] between, long[] end) => start.Length switch
    {
        0 => [],
        1 => [0],
        <= ExactLimit => Exact(start, between, end),
        _ => Search(start, between, end),
    };

    public static long Cost(int[] order, long[] start, long[,] between, long[] end)
    {
        if (order.Length == 0) return 0;
        var total = start[order[0]] + end[order[^1]];
        for (var i = 1; i < order.Length; i++) total += between[order[i - 1], order[i]];
        return total;
    }

    // Held-Karp: best cost of having visited a set of stops and standing on the last one.
    private static int[] Exact(long[] start, long[,] between, long[] end)
    {
        var n = start.Length;
        var sets = 1 << n;
        var best = new long[sets * n];
        var previous = new sbyte[sets * n];
        Array.Fill(best, long.MaxValue);
        for (var i = 0; i < n; i++) best[(1 << i) * n + i] = start[i];

        for (var set = 1; set < sets; set++)
            for (var last = 0; last < n; last++)
            {
                var cost = best[set * n + last];
                if (cost == long.MaxValue) continue;
                for (var next = 0; next < n; next++)
                {
                    if ((set & (1 << next)) != 0) continue;
                    var target = (set | (1 << next)) * n + next;
                    if (cost + between[last, next] >= best[target]) continue;
                    best[target] = cost + between[last, next];
                    previous[target] = (sbyte)last;
                }
            }

        var all = sets - 1;
        var at = Enumerable.Range(0, n).MinBy(i => best[all * n + i] + end[i]);
        var order = new int[n];
        for (var i = n - 1; i >= 0; i--)
        {
            order[i] = at;
            var before = previous[all * n + at];
            all ^= 1 << at;
            at = before;
        }
        return order;
    }

    // Local search, repeated from slightly shuffled versions of the best order so far.
    private static int[] Search(long[] start, long[,] between, long[] end)
    {
        const int rounds = 400;
        var random = new Random(1);
        var best = Improve(Nearest(start, between), start, between, end);
        var bestCost = Cost(best, start, between, end);
        for (var round = 0; round < rounds; round++)
        {
            var candidate = Improve(Shuffle(best, random), start, between, end);
            var cost = Cost(candidate, start, between, end);
            if (cost < bestCost) (best, bestCost) = (candidate, cost);
        }
        return best;
    }

    private static int[] Nearest(long[] start, long[,] between)
    {
        var left = Enumerable.Range(0, start.Length).ToHashSet();
        var order = new List<int>();
        while (left.Count > 0)
        {
            var next = order.Count == 0 ? left.MinBy(i => start[i]) : left.MinBy(i => between[order[^1], i]);
            order.Add(next);
            left.Remove(next);
        }
        return [.. order];
    }

    // Double bridge: swaps two neighbouring blocks, something single moves cannot undo easily.
    private static int[] Shuffle(int[] order, Random random)
    {
        var cuts = Enumerable.Range(0, 3).Select(_ => random.Next(order.Length + 1)).Order().ToArray();
        return [.. order[..cuts[0]], .. order[cuts[1]..cuts[2]], .. order[cuts[0]..cuts[1]], .. order[cuts[2]..]];
    }

    private static int[] Improve(int[] order, long[] start, long[,] between, long[] end)
    {
        var current = (int[])order.Clone();
        var cost = Cost(current, start, between, end);
        var candidate = new int[order.Length];
        for (var improved = true; improved;)
        {
            improved = false;
            for (var from = 0; from < order.Length; from++)
                for (var to = from + 1; to < order.Length; to++)
                {
                    // Reverse a stretch, or move up to three stops from one end of it to the other.
                    for (var move = 0; move <= 6; move++)
                    {
                        var length = to - from + 1;
                        if (move > 0 && (move + 1) / 2 >= length) break;
                        current.CopyTo(candidate, 0);
                        var stretch = candidate.AsSpan(from, length);
                        if (move == 0) stretch.Reverse();
                        else Rotate(stretch, move % 2 == 1 ? (move + 1) / 2 : length - (move + 1) / 2);
                        var newCost = Cost(candidate, start, between, end);
                        if (newCost >= cost) continue;
                        (current, candidate, cost, improved) = (candidate, current, newCost, true);
                    }
                }
        }
        return current;
    }

    private static void Rotate(Span<int> span, int by)
    {
        span[..by].Reverse();
        span[by..].Reverse();
        span.Reverse();
    }
}

using QuorraRutas.Web.Trips;

namespace QuorraRutas.Tests;

public class RouteOptimizerTests
{
    private static (long[] Start, long[,] Between, long[] End) RandomCosts(int n, int seed, bool symmetric = false)
    {
        var random = new Random(seed);
        var points = Enumerable.Range(0, n + 1).Select(_ => (X: random.Next(10_000), Y: random.Next(10_000))).ToArray();
        // One-way streets make each direction cost something different.
        long Cost(int a, int b) => (long)(Math.Sqrt(Math.Pow(points[a].X - points[b].X, 2) + Math.Pow(points[a].Y - points[b].Y, 2))
            * (symmetric ? 1 : 1 + random.NextDouble() * 0.4));
        var between = new long[n, n];
        for (var i = 0; i < n; i++)
            for (var j = 0; j < n; j++) between[i, j] = Cost(i, j);
        return ([.. Enumerable.Range(0, n).Select(i => Cost(n, i))], between, [.. Enumerable.Range(0, n).Select(i => Cost(i, n))]);
    }

    private static IEnumerable<int[]> Permutations(int n) => n == 0
        ? [[]]
        : Permutations(n - 1).SelectMany(p => Enumerable.Range(0, n).Select(at => (int[])[.. p[..at], n - 1, .. p[at..]]));

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(7)]
    public void Matches_trying_every_order(int n)
    {
        for (var seed = 0; seed < 10; seed++)
        {
            var (start, between, end) = RandomCosts(n, seed);
            if (seed % 2 == 0) Array.Clear(end);
            var expected = Permutations(n).Min(p => RouteOptimizer.Cost(p, start, between, end));
            Assert.Equal(expected, RouteOptimizer.Cost(RouteOptimizer.Solve(start, between, end), start, between, end));
        }
    }

    [Fact]
    public void Finds_the_known_best_order_with_the_most_stops()
    {
        // Stops along a line, given shuffled: the best is to go straight to the far end.
        const int n = 25;
        var place = Enumerable.Range(1, n).ToArray();
        new Random(3).Shuffle(place);
        var between = new long[n, n];
        for (var i = 0; i < n; i++)
            for (var j = 0; j < n; j++) between[i, j] = Math.Abs(place[i] - place[j]) * 100;

        var order = RouteOptimizer.Solve([.. place.Select(p => p * 100L)], between, new long[n]);

        Assert.Equal(Enumerable.Range(1, n), order.Select(i => place[i]));
    }

    [Fact]
    public void The_search_for_many_stops_visits_each_once_and_is_not_beaten_by_moving_one()
    {
        var (start, between, end) = RandomCosts(25, 8);
        var order = RouteOptimizer.Solve(start, between, end);
        Assert.Equal(Enumerable.Range(0, 25), order.Order());

        var cost = RouteOptimizer.Cost(order, start, between, end);
        for (var from = 0; from < 25; from++)
            for (var to = 0; to < 24; to++)
            {
                var moved = order.ToList();
                moved.RemoveAt(from);
                moved.Insert(to, order[from]);
                Assert.True(RouteOptimizer.Cost([.. moved], start, between, end) >= cost);
            }
    }

    [Fact]
    public void Without_stops_there_is_nothing_to_order() => Assert.Empty(RouteOptimizer.Solve([], new long[0, 0], []));
}

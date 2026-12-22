using QuorraRutas.Web.Data;
using QuorraRutas.Web.Maps;

namespace QuorraRutas.Web.Trips;

public class TripPlanner(IMapProvider maps, TimeProvider clock)
{
    public const int MaxStops = 25;

    // Far more than any real trip, so a stop without a road is only used when nothing else is left.
    private const long Unreachable = 1_000_000_000;

    /// <summary>
    /// Orders the pending stops. Stops already visited or skipped stay as they are, at the beginning.
    /// </summary>
    /// <param name="from">Where the car is now; null to leave from the starting point or the last stop visited.</param>
    public async Task Optimize(Trip trip, LatLng? from, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var pending = trip.Pending.ToList();
        if (pending.Count == 0) throw new UserException("No quedan paradas para ordenar.");

        var lastDone = trip.Stops.Where(s => s.Status == StopStatus.Done).MaxBy(s => s.Position);
        var origin = from ?? await maps.Locate(
            lastDone?.Spot ?? trip.Start ?? throw new UserException("Elegí desde dónde salís."), now, ct);

        var origins = new List<LatLng> { origin };
        foreach (var stop in pending) origins.Add(await maps.Locate(stop.Spot, now, ct));
        var destinations = origins.Skip(1).ToList();
        if (trip.ReturnToStart)
            destinations.Add(await maps.Locate(trip.Start ?? throw new UserException("Elegí el punto de salida para poder volver."), now, ct));

        var approximate = false;
        Leg?[,] legs;
        try
        {
            legs = await maps.Matrix(origins, destinations, ct);
        }
        catch (LimitReachedException)
        {
            legs = StraightLine.Matrix(origins, destinations);
            approximate = true;
        }

        var order = Order(trip, pending, legs);

        trip.ClearDistances();
        var position = 0;
        foreach (var stop in trip.Stops.Where(s => s.Status != StopStatus.Pending).OrderBy(s => s.Position)) stop.Position = position++;
        var row = 0;
        foreach (var index in order)
        {
            var stop = pending[index];
            var leg = legs[row, index] ?? throw new UserException($"Google no encuentra un camino en auto hasta «{stop.Spot.Name}». Revisá su ubicación.");
            stop.Position = position++;
            (stop.LegMeters, stop.LegSeconds) = (leg.Meters, leg.Seconds);
            row = index + 1;
        }
        if (trip.ReturnToStart)
        {
            var leg = legs[row, pending.Count] ?? throw new UserException("Google no encuentra un camino en auto para volver al inicio.");
            (trip.ReturnMeters, trip.ReturnSeconds) = (leg.Meters, leg.Seconds);
        }
        trip.OptimizedAt = now;
        trip.Approximate = approximate;
    }

    private static List<int> Order(Trip trip, List<Stop> pending, Leg?[,] legs)
    {
        long Cost(int row, int column) =>
            legs[row, column] is { } leg ? trip.OptimizeBy == OptimizeBy.Distance ? leg.Meters : leg.Seconds : Unreachable;

        // Fixed stops leave the problem: the first becomes the start, and the last becomes the finish.
        var last = pending.FindIndex(s => s.Pin == StopPin.Last);
        var first = pending.FindIndex(s => s.Pin == StopPin.First);
        var free = Enumerable.Range(0, pending.Count).Where(i => i != first && i != last).ToArray();

        var n = free.Length;
        var start = new long[n];
        var end = new long[n];
        var between = new long[n, n];
        for (var i = 0; i < n; i++)
        {
            start[i] = Cost(first + 1, free[i]); // Row 0 is the origin, so "none" (-1) lands there.
            end[i] = last >= 0 ? Cost(free[i] + 1, last) : trip.ReturnToStart ? Cost(free[i] + 1, pending.Count) : 0;
            for (var j = 0; j < n; j++) between[i, j] = i == j ? 0 : Cost(free[i] + 1, free[j]);
        }

        var order = new List<int>();
        if (first >= 0) order.Add(first);
        order.AddRange(RouteOptimizer.Solve(start, between, end).Select(i => free[i]));
        if (last >= 0) order.Add(last);
        return order;
    }
}

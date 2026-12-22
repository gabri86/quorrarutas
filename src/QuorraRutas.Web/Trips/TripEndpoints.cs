using Microsoft.EntityFrameworkCore;
using QuorraRutas.Web.Data;
using QuorraRutas.Web.Maps;

namespace QuorraRutas.Web.Trips;

public record SpotDto(string Name, string? Address, string? PlaceId, double? Lat, double? Lng, bool Manual, bool Precise, DateTime? LocatedAt)
{
    public static SpotDto From(Spot s) => new(s.Name, s.Address, s.PlaceId, s.Lat, s.Lng, s.Manual, s.Precise, s.LocatedAt);

    public Spot ToSpot(DateTime now)
    {
        var name = (Name ?? "").Trim();
        if (name.Length is 0 or > 200) throw new UserException("Poné un nombre de hasta 200 letras.");
        if (Address?.Length > 500 || PlaceId?.Length > 500) throw new UserException("La dirección es demasiado larga.");
        if (Lat is < -90 or > 90 || Lng is < -180 or > 180 || Lat is null != Lng is null) throw new UserException("La ubicación no es válida.");
        if (Lat is null && PlaceId is null) throw new UserException("Falta la ubicación.");
        // Never newer than now, so a copied place keeps its real age.
        var located = LocatedAt?.ToUniversalTime() is { } at && at < now ? at : now;
        return new Spot
        {
            Name = name, Address = Address ?? "", PlaceId = Manual ? null : PlaceId, Lat = Lat, Lng = Lng,
            Manual = Manual || PlaceId is null, Precise = Manual || Precise, LocatedAt = located,
        };
    }
}

public record StopDto(int Id, SpotDto Spot, StopStatus Status, StopPin Pin, int? LegMeters, int? LegSeconds);
public record TripDto(int Id, string Name, DateTime CreatedAt, SpotDto? Start, bool ReturnToStart, OptimizeBy OptimizeBy,
    DateTime? OptimizedAt, bool Approximate, int? ReturnMeters, int? ReturnSeconds, IEnumerable<StopDto> Stops)
{
    public static TripDto From(Trip t) => new(t.Id, t.Name, t.CreatedAt, t.Start is null ? null : SpotDto.From(t.Start), t.ReturnToStart,
        t.OptimizeBy, t.OptimizedAt, t.Approximate, t.ReturnMeters, t.ReturnSeconds,
        t.Stops.OrderBy(s => s.Position).Select(s => new StopDto(s.Id, SpotDto.From(s.Spot), s.Status, s.Pin, s.LegMeters, s.LegSeconds)));
}

public record TripSummary(int Id, string Name, DateTime CreatedAt, int Total, int Pending);
public record TripInput(string Name, SpotDto? Start, bool ReturnToStart, OptimizeBy OptimizeBy);
public record NewTripInput(string Name);
public record StopInput(SpotDto? Spot, StopStatus? Status, StopPin? Pin);
public record OptimizeInput(double? Lat, double? Lng);
public record PlaceDto(int Id, SpotDto Spot, bool IsHome);
public record PlaceInput(SpotDto Spot, bool IsHome);

public static class TripEndpoints
{
    public static void MapTrips(this RouteGroupBuilder api)
    {
        api.MapGet("/trips", async (RutasDb db) => await db.Trips.OrderByDescending(t => t.CreatedAt)
            .Select(t => new TripSummary(t.Id, t.Name, t.CreatedAt, t.Stops.Count, t.Stops.Count(s => s.Status == StopStatus.Pending)))
            .ToListAsync());

        api.MapPost("/trips", async (NewTripInput input, RutasDb db) =>
        {
            var home = await db.Places.FirstOrDefaultAsync(p => p.IsHome);
            var trip = new Trip { Name = TripName(input.Name), Start = home?.Spot.Copy() };
            db.Trips.Add(trip);
            await db.SaveChangesAsync();
            return TripDto.From(trip);
        });

        var one = api.MapGroup("/trips/{id:int}");

        one.MapGet("", async (int id, RutasDb db) => TripDto.From(await Find(db, id)));

        one.MapPut("", async (int id, TripInput input, RutasDb db, TimeProvider clock) =>
        {
            var trip = await Find(db, id);
            var start = input.Start?.ToSpot(clock.GetUtcNow().UtcDateTime);
            if (start?.Lat != trip.Start?.Lat || start?.Lng != trip.Start?.Lng
                || input.ReturnToStart != trip.ReturnToStart || input.OptimizeBy != trip.OptimizeBy) trip.ClearDistances();
            trip.Name = TripName(input.Name);
            trip.Start = start;
            trip.ReturnToStart = input.ReturnToStart;
            trip.OptimizeBy = input.OptimizeBy;
            await db.SaveChangesAsync();
            return TripDto.From(trip);
        });

        one.MapDelete("", async (int id, RutasDb db) =>
        {
            db.Trips.Remove(await Find(db, id));
            await db.SaveChangesAsync();
        });

        one.MapPost("/duplicate", async (int id, RutasDb db) =>
        {
            var source = await Find(db, id);
            var copy = new Trip
            {
                Name = source.Name, Start = source.Start?.Copy(), ReturnToStart = source.ReturnToStart, OptimizeBy = source.OptimizeBy,
                Stops = [.. source.Stops.OrderBy(s => s.Position).Select((s, i) => new Stop { Position = i, Spot = s.Spot.Copy(), Pin = s.Pin })],
            };
            db.Trips.Add(copy);
            await db.SaveChangesAsync();
            return TripDto.From(copy);
        });

        one.MapPost("/stops", async (int id, SpotDto[] spots, RutasDb db, TimeProvider clock) =>
        {
            var trip = await Find(db, id);
            if (trip.Stops.Count + spots.Length > TripPlanner.MaxStops)
                throw new UserException($"Un recorrido puede tener hasta {TripPlanner.MaxStops} paradas.");
            var position = trip.Stops.Count == 0 ? 0 : trip.Stops.Max(s => s.Position) + 1;
            foreach (var spot in spots)
                trip.Stops.Add(new Stop { Position = position++, Spot = spot.ToSpot(clock.GetUtcNow().UtcDateTime) });
            trip.ClearDistances();
            await db.SaveChangesAsync();
            return TripDto.From(trip);
        });

        one.MapPut("/stops/{stopId:int}", async (int id, int stopId, StopInput input, RutasDb db, TimeProvider clock) =>
        {
            var trip = await Find(db, id);
            var stop = FindStop(trip, stopId);
            if (input.Spot is not null)
            {
                var spot = input.Spot.ToSpot(clock.GetUtcNow().UtcDateTime);
                if (spot.Lat != stop.Spot.Lat || spot.Lng != stop.Spot.Lng) trip.ClearDistances();
                stop.Spot = spot;
            }
            if (input.Pin is { } pin && pin != stop.Pin)
            {
                foreach (var other in trip.Stops.Where(s => s.Pin == pin)) other.Pin = StopPin.None;
                stop.Pin = pin;
                trip.ClearDistances();
            }
            if (input.Status is { } status && status != stop.Status)
            {
                // Visiting the next stop keeps the plan. Anything else changes the legs that remain.
                var asPlanned = status == StopStatus.Done && trip.Pending.FirstOrDefault() == stop;
                if (!asPlanned) trip.ClearDistances();
                stop.Status = status;
                if (status == StopStatus.Done && !asPlanned) MoveBeforePending(trip, stop);
            }
            await db.SaveChangesAsync();
            return TripDto.From(trip);
        });

        one.MapDelete("/stops/{stopId:int}", async (int id, int stopId, RutasDb db) =>
        {
            var trip = await Find(db, id);
            trip.Stops.Remove(FindStop(trip, stopId));
            trip.ClearDistances();
            await db.SaveChangesAsync();
            return TripDto.From(trip);
        });

        one.MapPut("/order", async (int id, int[] stopIds, RutasDb db) =>
        {
            var trip = await Find(db, id);
            var pending = trip.Pending.ToList();
            if (stopIds.Length != pending.Count || !stopIds.ToHashSet().SetEquals(pending.Select(s => s.Id)))
                throw new UserException("El recorrido cambió en otro lado. Volvé a abrirlo.", 409);
            var positions = pending.Select(s => s.Position).ToList();
            for (var i = 0; i < stopIds.Length; i++) pending.Single(s => s.Id == stopIds[i]).Position = positions[i];
            trip.ClearDistances();
            await db.SaveChangesAsync();
            return TripDto.From(trip);
        });

        one.MapPost("/optimize", async (int id, OptimizeInput input, RutasDb db, TripPlanner planner, CancellationToken ct) =>
        {
            var trip = await Find(db, id);
            LatLng? from = input is { Lat: >= -90 and <= 90, Lng: >= -180 and <= 180 } ? new LatLng(input.Lat.Value, input.Lng.Value) : null;
            await planner.Optimize(trip, from, ct);
            await db.SaveChangesAsync(ct);
            return TripDto.From(trip);
        });

        MapPlaces(api);
    }

    private static void MapPlaces(RouteGroupBuilder api)
    {
        api.MapGet("/places", async (RutasDb db) =>
            (await db.Places.ToListAsync()).OrderByDescending(p => p.IsHome).ThenBy(p => p.Spot.Name, StringComparer.CurrentCultureIgnoreCase).Select(Dto));

        api.MapPost("/places", async (PlaceInput input, RutasDb db, TimeProvider clock) =>
        {
            var place = new SavedPlace { Spot = input.Spot.ToSpot(clock.GetUtcNow().UtcDateTime) };
            db.Places.Add(place);
            await SetHome(db, place, input.IsHome);
            await db.SaveChangesAsync();
            return Dto(place);
        });

        api.MapPut("/places/{id:int}", async (int id, PlaceInput input, RutasDb db, TimeProvider clock) =>
        {
            var place = await db.Places.FindAsync(id) ?? throw new UserException("Ese lugar ya no existe.", 404);
            place.Spot = input.Spot.ToSpot(clock.GetUtcNow().UtcDateTime);
            await SetHome(db, place, input.IsHome);
            await db.SaveChangesAsync();
            return Dto(place);
        });

        api.MapDelete("/places/{id:int}", async (int id, RutasDb db) =>
        {
            db.Places.Remove(await db.Places.FindAsync(id) ?? throw new UserException("Ese lugar ya no existe.", 404));
            await db.SaveChangesAsync();
        });
    }

    private static PlaceDto Dto(SavedPlace p) => new(p.Id, SpotDto.From(p.Spot), p.IsHome);

    private static async Task SetHome(RutasDb db, SavedPlace place, bool isHome)
    {
        if (isHome)
            foreach (var other in await db.Places.Where(p => p.IsHome).ToListAsync()) other.IsHome = false;
        place.IsHome = isHome;
    }

    private static void MoveBeforePending(Trip trip, Stop done)
    {
        var order = trip.Stops.Where(s => s != done).OrderBy(s => s.Position).ToList();
        var at = order.FindIndex(s => s.Status == StopStatus.Pending);
        order.Insert(at < 0 ? order.Count : at, done);
        for (var i = 0; i < order.Count; i++) order[i].Position = i;
    }

    private static string TripName(string? name) =>
        name?.Trim() is { Length: > 0 and <= 100 } trimmed ? trimmed : throw new UserException("Poné un nombre de hasta 100 letras.");

    private static async Task<Trip> Find(RutasDb db, int id) =>
        await db.Trips.Include(t => t.Stops).FirstOrDefaultAsync(t => t.Id == id) ?? throw new UserException("Ese recorrido ya no existe.", 404);

    private static Stop FindStop(Trip trip, int id) =>
        trip.Stops.FirstOrDefault(s => s.Id == id) ?? throw new UserException("Esa parada ya no existe.", 404);
}

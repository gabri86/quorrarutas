using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using QuorraRutas.Web.Data;
using QuorraRutas.Web.Trips;

namespace QuorraRutas.Web.Maps;

public record SearchInput(string Text, string Session, double? Lat, double? Lng);
public record ResolveInput(string PlaceId, string Session, string Name);
public record GeocodeInput(string[] Lines, double? Lat, double? Lng);
public record GeocodeResult(string Line, SpotDto? Spot, string? Error);
public record MapKey(string? Key, string? Reason);
public record UsageDto(string Service, string Label, int Count, int Limit);

public static class MapEndpoints
{
    public static void MapMaps(this RouteGroupBuilder api)
    {
        // Each key handed out draws one map, which Google counts as one use.
        api.MapPost("/map", async (UsageMeter meter, IOptions<RutasOptions> options, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(options.Value.GoogleBrowserKey)) return new MapKey(null, "Falta configurar la clave del mapa.");
            try
            {
                await meter.Spend(MapServices.Map, 1, ct);
                return new MapKey(options.Value.GoogleBrowserKey, null);
            }
            catch (LimitReachedException e)
            {
                return new MapKey(null, e.Message);
            }
        });

        // POST keeps the addresses out of URLs, and so out of any log.
        api.MapPost("/search", async (SearchInput input, IMapProvider maps, RutasDb db, CancellationToken ct) =>
        {
            var text = (input.Text ?? "").Trim();
            if (text.Length is < 3 or > 200) return [];
            return await maps.Suggest(text, input.Session, await Near(db, input.Lat, input.Lng), ct);
        });

        api.MapPost("/resolve", async (ResolveInput input, IMapProvider maps, TimeProvider clock, CancellationToken ct) =>
            SpotDto.From((await maps.Resolve(input.PlaceId, input.Session, ct)).ToSpot(input.Name, clock.GetUtcNow().UtcDateTime)));

        api.MapPost("/geocode", async (GeocodeInput input, IMapProvider maps, RutasDb db, TimeProvider clock, CancellationToken ct) =>
        {
            var lines = input.Lines.Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
            if (lines.Count > TripPlanner.MaxStops) throw new UserException($"Pegá hasta {TripPlanner.MaxStops} direcciones por vez.");
            if (lines.Any(l => l.Length > 200)) throw new UserException("Hay un renglón demasiado largo. Va una dirección por renglón.");
            var near = await Near(db, input.Lat, input.Lng);
            var places = await db.Places.ToListAsync(ct);
            var now = clock.GetUtcNow().UtcDateTime;

            var results = new List<GeocodeResult>();
            foreach (var line in lines)
            {
                if (SpotLocator.ParseCoordinates(line) is { } point)
                    results.Add(new(line, new SpotDto(line, "", null, point.Lat, point.Lng, true, true, now), null));
                else if (places.FirstOrDefault(p => string.Equals(p.Spot.Name, line, StringComparison.CurrentCultureIgnoreCase)) is { } saved)
                    results.Add(new(line, SpotDto.From(saved.Spot), null));
                else
                    try
                    {
                        var found = await maps.Geocode(line, near, ct);
                        results.Add(found is null
                            ? new(line, null, "No la encontré.")
                            : new(line, SpotDto.From(found.ToSpot(line, now)), null));
                    }
                    catch (UserException e)
                    {
                        results.Add(new(line, null, e.Message));
                    }
            }
            return results;
        });

        api.MapGet("/usage", async (RutasDb db, UsageMeter meter, IOptions<RutasOptions> options) =>
        {
            var month = meter.Month;
            var counts = await db.Usage.Where(u => u.Month == month).ToDictionaryAsync(u => u.Service, u => u.Count);
            return MapServices.All.Select(s => new UsageDto(s, MapServices.Label(s), counts.GetValueOrDefault(s), options.Value.EffectiveLimit));
        });
    }

    private static async Task<LatLng?> Near(RutasDb db, double? lat, double? lng)
    {
        if (lat is >= -90 and <= 90 && lng is >= -180 and <= 180) return new LatLng(lat.Value, lng.Value);
        var home = await db.Places.FirstOrDefaultAsync(p => p.IsHome);
        return home?.Spot is { Lat: { } homeLat, Lng: { } homeLng } ? new LatLng(homeLat, homeLng) : null;
    }
}

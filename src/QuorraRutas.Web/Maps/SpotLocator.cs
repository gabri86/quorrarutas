using System.Globalization;
using System.Text.RegularExpressions;
using QuorraRutas.Web.Data;

namespace QuorraRutas.Web.Maps;

public static partial class SpotLocator
{
    /// <summary>Google lets coordinates be kept for 30 days; one less leaves room for the daily cleanup.</summary>
    public static readonly TimeSpan Validity = TimeSpan.FromDays(29);

    public static bool Expired(this Spot spot, DateTime now) =>
        !spot.Manual && spot.PlaceId is not null && now - spot.LocatedAt > Validity;

    /// <summary>The coordinates, asked for again if they were deleted for being too old.</summary>
    public static async Task<LatLng> Locate(this IMapProvider maps, Spot spot, DateTime now, CancellationToken ct)
    {
        if (spot is { Lat: { } lat, Lng: { } lng } && !spot.Expired(now)) return new LatLng(lat, lng);
        if (spot.PlaceId is null) throw new UserException($"Falta la ubicación de «{spot.Name}». Marcala en el mapa.");
        var found = await maps.Resolve(spot.PlaceId, null, ct);
        (spot.Lat, spot.Lng, spot.PlaceId, spot.LocatedAt) = (found.Point.Lat, found.Point.Lng, found.PlaceId, now);
        return found.Point;
    }

    public static Spot ToSpot(this Located found, string name, DateTime now) => new()
    {
        Name = name,
        Address = found.Address,
        PlaceId = found.PlaceId,
        Lat = found.Point.Lat,
        Lng = found.Point.Lng,
        LocatedAt = now,
        Precise = found.Precise,
    };

    /// <summary>Reads "-34.6177, -68.3301", as copied from Google Maps.</summary>
    public static LatLng? ParseCoordinates(string text)
    {
        var match = Coordinates().Match(text);
        if (!match.Success) return null;
        var lat = double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        var lng = double.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
        return Math.Abs(lat) <= 90 && Math.Abs(lng) <= 180 ? new LatLng(lat, lng) : null;
    }

    [GeneratedRegex(@"^\s*\(?(-?\d{1,2}\.\d+)\s*,\s*(-?\d{1,3}\.\d+)\)?\s*$")]
    private static partial Regex Coordinates();
}

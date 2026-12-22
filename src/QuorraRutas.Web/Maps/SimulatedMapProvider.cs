using System.Security.Cryptography;
using System.Text;

namespace QuorraRutas.Web.Maps;

/// <summary>Turns any text into a fixed point around San Rafael. For development and tests.</summary>
public class SimulatedMapProvider(UsageMeter meter) : IMapProvider
{
    public async Task<IReadOnlyList<Suggestion>> Suggest(string text, string session, LatLng? near, CancellationToken ct)
    {
        await meter.Spend(MapServices.Autocomplete, 1, ct);
        return [.. new[] { "", " Norte", " Sur" }.Select(suffix => new Suggestion($"sim:{text}{suffix}", text + suffix, "San Rafael, Mendoza"))];
    }

    public async Task<Located> Resolve(string placeId, string? session, CancellationToken ct)
    {
        await meter.Spend(MapServices.Details, 1, ct);
        return Locate(placeId[4..]);
    }

    public async Task<Located?> Geocode(string text, LatLng? near, CancellationToken ct)
    {
        await meter.Spend(MapServices.Geocoding, 1, ct);
        return text.Contains("inexistente", StringComparison.OrdinalIgnoreCase) ? null : Locate(text);
    }

    public async Task<Leg?[,]> Matrix(IReadOnlyList<LatLng> origins, IReadOnlyList<LatLng> destinations, CancellationToken ct)
    {
        await meter.Spend(MapServices.Matrix, origins.Count * destinations.Count, ct);
        return StraightLine.Matrix(origins, destinations);
    }

    private static Located Locate(string text)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(text.ToLowerInvariant()));
        double Offset(int at) => (BitConverter.ToUInt16(hash, at) / 65535.0 - 0.5) * 0.06;
        return new Located($"{text}, San Rafael, Mendoza", $"sim:{text}", new LatLng(-34.6177 + Offset(0), -68.3301 + Offset(2)), text.Any(char.IsDigit));
    }
}

/// <summary>Estimate for when Google cannot be used: streets are about 30% longer than a straight line.</summary>
public static class StraightLine
{
    private const double Detour = 1.3;
    private const double MetersPerSecond = 30 / 3.6;

    public static Leg?[,] Matrix(IReadOnlyList<LatLng> origins, IReadOnlyList<LatLng> destinations)
    {
        var legs = new Leg?[origins.Count, destinations.Count];
        for (var i = 0; i < origins.Count; i++)
            for (var j = 0; j < destinations.Count; j++)
            {
                var meters = origins[i].MetersTo(destinations[j]) * Detour;
                legs[i, j] = new Leg((int)Math.Round(meters), (int)Math.Round(meters / MetersPerSecond));
            }
        return legs;
    }
}

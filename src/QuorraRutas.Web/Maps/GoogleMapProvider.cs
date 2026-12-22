using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace QuorraRutas.Web.Maps;

public class GoogleMapProvider(HttpClient http, UsageMeter meter, IOptions<RutasOptions> options, ILogger<GoogleMapProvider> logger)
    : IMapProvider
{
    private const int MaxElements = 625;

    public async Task<IReadOnlyList<Suggestion>> Suggest(string text, string session, LatLng? near, CancellationToken ct)
    {
        await meter.Spend(MapServices.Autocomplete, 1, ct);
        var body = new Dictionary<string, object?>
        {
            ["input"] = text,
            ["sessionToken"] = session,
            ["languageCode"] = "es",
        };
        if (near is { } point)
            body["locationBias"] = new { circle = new { center = new { latitude = point.Lat, longitude = point.Lng }, radius = 50_000.0 } };

        using var json = await Send(HttpMethod.Post, "https://places.googleapis.com/v1/places:autocomplete", body,
            "suggestions.placePrediction.placeId,suggestions.placePrediction.text.text,suggestions.placePrediction.structuredFormat", ct);
        if (!json.RootElement.TryGetProperty("suggestions", out var suggestions)) return [];

        var found = new List<Suggestion>();
        foreach (var item in suggestions.EnumerateArray())
        {
            if (!item.TryGetProperty("placePrediction", out var place)) continue;
            var name = Text(place, "structuredFormat", "mainText", "text") ?? Text(place, "text", "text") ?? "";
            found.Add(new Suggestion(place.GetProperty("placeId").GetString()!, name, Text(place, "structuredFormat", "secondaryText", "text") ?? ""));
        }
        return found;
    }

    public async Task<Located> Resolve(string placeId, string? session, CancellationToken ct)
    {
        await meter.Spend(MapServices.Details, 1, ct);
        var url = $"https://places.googleapis.com/v1/places/{Uri.EscapeDataString(placeId)}?languageCode=es";
        if (!string.IsNullOrEmpty(session)) url += $"&sessionToken={Uri.EscapeDataString(session)}";
        // Only Essentials fields: asking for the name as well would be billed at a dearer rate.
        using var json = await Send(HttpMethod.Get, url, null, "id,location,formattedAddress", ct);
        var root = json.RootElement;
        var location = root.GetProperty("location");
        return new Located(
            Text(root, "formattedAddress") ?? "",
            Text(root, "id") ?? placeId,
            new LatLng(location.GetProperty("latitude").GetDouble(), location.GetProperty("longitude").GetDouble()),
            true);
    }

    public async Task<Located?> Geocode(string text, LatLng? near, CancellationToken ct)
    {
        await meter.Spend(MapServices.Geocoding, 1, ct);
        var url = "https://maps.googleapis.com/maps/api/geocode/json?language=es"
            + $"&region={Uri.EscapeDataString(options.Value.Region)}&address={Uri.EscapeDataString(text)}"
            + $"&key={Uri.EscapeDataString(options.Value.GoogleServerKey!)}";
        if (near is { } p)
            url += string.Create(CultureInfo.InvariantCulture, $"&bounds={p.Lat - 0.3:F6},{p.Lng - 0.3:F6}%7C{p.Lat + 0.3:F6},{p.Lng + 0.3:F6}");

        using var json = await Send(HttpMethod.Get, url, null, null, ct);
        var root = json.RootElement;
        var status = Text(root, "status");
        if (status == "ZERO_RESULTS") return null;
        if (status != "OK") throw Failure($"{status}: {Text(root, "error_message")}");

        var result = root.GetProperty("results")[0];
        var geometry = result.GetProperty("geometry");
        var location = geometry.GetProperty("location");
        var partial = result.TryGetProperty("partial_match", out var match) && match.GetBoolean();
        return new Located(
            Text(result, "formatted_address") ?? text,
            Text(result, "place_id")!,
            new LatLng(location.GetProperty("lat").GetDouble(), location.GetProperty("lng").GetDouble()),
            !partial && Text(geometry, "location_type") is "ROOFTOP" or "RANGE_INTERPOLATED");
    }

    public async Task<Leg?[,]> Matrix(IReadOnlyList<LatLng> origins, IReadOnlyList<LatLng> destinations, CancellationToken ct)
    {
        await meter.Spend(MapServices.Matrix, origins.Count * destinations.Count, ct);
        var legs = new Leg?[origins.Count, destinations.Count];
        var rows = Math.Max(1, MaxElements / destinations.Count);
        for (var first = 0; first < origins.Count; first += rows)
        {
            var body = new
            {
                origins = origins.Skip(first).Take(rows).Select(Waypoint),
                destinations = destinations.Select(Waypoint),
                travelMode = "DRIVE",
                routingPreference = "TRAFFIC_UNAWARE",
            };
            using var json = await Send(HttpMethod.Post, "https://routes.googleapis.com/distanceMatrix/v2:computeRouteMatrix", body,
                "originIndex,destinationIndex,status,condition,distanceMeters,duration", ct);
            foreach (var element in json.RootElement.EnumerateArray())
            {
                if (element.TryGetProperty("status", out var status) && status.TryGetProperty("code", out var code) && code.GetInt32() != 0)
                    throw Failure($"matrix element: {status}");
                if (Text(element, "condition") != "ROUTE_EXISTS") continue;
                // Zero values are left out of the response.
                var origin = first + Number(element, "originIndex");
                var seconds = double.Parse((Text(element, "duration") ?? "0s").TrimEnd('s'), CultureInfo.InvariantCulture);
                legs[origin, Number(element, "destinationIndex")] = new Leg(Number(element, "distanceMeters"), (int)Math.Round(seconds));
            }
        }
        return legs;
    }

    private static object Waypoint(LatLng p) =>
        new { waypoint = new { location = new { latLng = new { latitude = p.Lat, longitude = p.Lng } } } };

    private static int Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) ? value.GetInt32() : 0;

    private static string? Text(JsonElement element, params string[] path)
    {
        foreach (var name in path)
            if (!element.TryGetProperty(name, out element)) return null;
        return element.GetString();
    }

    private async Task<JsonDocument> Send(HttpMethod method, string url, object? body, string? fields, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, url);
        if (fields is not null)
        {
            request.Headers.Add("X-Goog-Api-Key", options.Value.GoogleServerKey);
            request.Headers.Add("X-Goog-FieldMask", fields);
        }
        if (body is not null) request.Content = JsonContent.Create(body);
        try
        {
            using var response = await http.SendAsync(request, ct);
            var content = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode) throw Failure($"HTTP {(int)response.StatusCode}: {content}");
            return JsonDocument.Parse(content);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            throw Failure(e.Message);
        }
    }

    private UserException Failure(string detail)
    {
        logger.LogError("Google Maps: {Detail}", detail);
        return new UserException("Google Maps no respondió bien. Probá de nuevo; si sigue, el detalle está en los logs del contenedor.", 502);
    }
}

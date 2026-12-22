using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using QuorraRutas.Web;
using QuorraRutas.Web.Data;
using QuorraRutas.Web.Maps;
using QuorraRutas.Web.Trips;

namespace QuorraRutas.Tests;

public class TripTests
{
    /// <summary>A place along one street, at the given number of blocks to the east.</summary>
    private static SpotDto At(int blocks, string? name = null) => new(name ?? $"Cuadra {blocks}", "", null, -34.6, -68.4 + blocks * 0.001, true, true, null);

    private static async Task<T> Read<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<T>(RutasApp.Json))!;
    }

    private static async Task<TripDto> NewTrip(HttpClient client, bool returnToStart, params int[] blocks)
    {
        var trip = await Read<TripDto>(await client.PostAsJsonAsync("/api/trips", new NewTripInput("Prueba")));
        await Read<TripDto>(await client.PutAsJsonAsync($"/api/trips/{trip.Id}", new TripInput("Prueba", At(0, "Casa"), returnToStart, OptimizeBy.Distance), RutasApp.Json));
        return await Read<TripDto>(await client.PostAsJsonAsync($"/api/trips/{trip.Id}/stops", blocks.Select(b => At(b)), RutasApp.Json));
    }

    private static async Task<TripDto> Optimize(HttpClient client, int id, object? from = null) =>
        await Read<TripDto>(await client.PostAsJsonAsync($"/api/trips/{id}/optimize", from ?? new { }));

    private static async Task<TripDto> Change(HttpClient client, int trip, int stop, StopInput change) =>
        await Read<TripDto>(await client.PutAsJsonAsync($"/api/trips/{trip}/stops/{stop}", change, RutasApp.Json));

    private static IEnumerable<string> Names(TripDto trip) => trip.Stops.Select(s => s.Spot.Name);

    [Fact]
    public async Task Needs_the_password()
    {
        using var app = new RutasApp();
        var client = app.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/trips")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/login", new { password = "otra" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync("/api/map", null)).StatusCode);
        for (var i = 0; i < 9; i++) await client.PostAsJsonAsync("/api/login", new { password = "otra" });
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.PostAsJsonAsync("/api/login", new { password = RutasApp.Password })).StatusCode);
    }

    [Fact]
    public async Task Orders_stops_and_adds_up_the_way_back()
    {
        using var app = new RutasApp();
        var client = await app.SignedIn();
        var trip = await NewTrip(client, returnToStart: false, 30, 10, 20);

        trip = await Optimize(client, trip.Id);
        Assert.Equal(["Cuadra 10", "Cuadra 20", "Cuadra 30"], Names(trip));
        Assert.Null(trip.ReturnMeters);
        Assert.All(trip.Stops, s => Assert.True(s.LegMeters > 0));
        var oneWay = trip.Stops.Sum(s => s.LegMeters!.Value);

        await client.PutAsJsonAsync($"/api/trips/{trip.Id}", new TripInput("Prueba", trip.Start, true, OptimizeBy.Distance), RutasApp.Json);
        trip = await Optimize(client, trip.Id);
        // All on one street: there and back is twice as far, whichever stops are left for the way back.
        Assert.InRange(trip.ReturnMeters!.Value + trip.Stops.Sum(s => s.LegMeters!.Value) - 2 * oneWay, -5, 5);
    }

    [Fact]
    public async Task Fixed_stops_stay_in_place()
    {
        using var app = new RutasApp();
        var client = await app.SignedIn();
        var trip = await NewTrip(client, returnToStart: false, 10, 20, 30, 40);
        int Id(int blocks) => trip.Stops.Single(s => s.Spot.Name == $"Cuadra {blocks}").Id;
        await Change(client, trip.Id, Id(30), new StopInput(null, null, StopPin.First));
        await Change(client, trip.Id, Id(20), new StopInput(null, null, StopPin.Last));

        Assert.Equal(["Cuadra 30", "Cuadra 40", "Cuadra 10", "Cuadra 20"], Names(await Optimize(client, trip.Id)));
    }

    [Fact]
    public async Task Reorders_only_what_is_left_from_where_the_car_is()
    {
        using var app = new RutasApp();
        var client = await app.SignedIn();
        var trip = await Optimize(client, (await NewTrip(client, returnToStart: false, 10, 20, 30, 40)).Id);

        trip = await Change(client, trip.Id, trip.Stops.First().Id, new StopInput(null, StopStatus.Done, null));
        Assert.NotNull(trip.OptimizedAt);
        trip = await Change(client, trip.Id, trip.Stops.ElementAt(1).Id, new StopInput(null, StopStatus.Skipped, null));
        Assert.Null(trip.OptimizedAt);

        trip = await Optimize(client, trip.Id, new { lat = -34.6, lng = -68.4 + 0.05 });
        Assert.Equal(["Cuadra 10", "Cuadra 20", "Cuadra 40", "Cuadra 30"], Names(trip));
    }

    [Fact]
    public async Task Manual_order_and_new_stops_discard_the_distances()
    {
        using var app = new RutasApp();
        var client = await app.SignedIn();
        var trip = await Optimize(client, (await NewTrip(client, returnToStart: true, 10, 20)).Id);

        var reversed = trip.Stops.Select(s => s.Id).Reverse().ToArray();
        trip = await Read<TripDto>(await client.PutAsJsonAsync($"/api/trips/{trip.Id}/order", reversed));
        Assert.Equal(reversed, trip.Stops.Select(s => s.Id));
        Assert.Null(trip.OptimizedAt);
        Assert.All(trip.Stops, s => Assert.Null(s.LegMeters));
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync($"/api/trips/{trip.Id}/order", reversed[..1])).StatusCode);

        var many = Enumerable.Range(0, 24).Select(b => At(b));
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/api/trips/{trip.Id}/stops", many, RutasApp.Json)).StatusCode);
    }

    [Fact]
    public async Task At_the_cap_it_orders_in_a_straight_line_and_says_so()
    {
        using var app = new RutasApp(limit: 10);
        var client = await app.SignedIn();
        var trip = await NewTrip(client, returnToStart: false, 20, 10);
        Assert.False((await Optimize(client, trip.Id)).Approximate); // 3 x 2 = 6
        trip = await Optimize(client, trip.Id); // 12 would go over
        Assert.True(trip.Approximate);
        Assert.Equal(["Cuadra 10", "Cuadra 20"], Names(trip));
        Assert.Equal(6, (await Read<UsageDto[]>(await client.GetAsync("/api/usage"))).Single(u => u.Service == MapServices.Matrix).Count);
    }

    [Fact]
    public async Task Simultaneous_uses_never_exceed_the_cap()
    {
        using var app = new RutasApp(limit: 5);
        var client = await app.SignedIn();
        var keys = await Task.WhenAll(Enumerable.Range(0, 12).Select(async _ => await Read<MapKey>(await client.PostAsync("/api/map", null))));
        Assert.Equal(5, keys.Count(k => k.Key is not null));
    }

    [Fact]
    public async Task Pasted_lines_accept_coordinates_and_saved_places()
    {
        using var app = new RutasApp();
        var client = await app.SignedIn();
        await Read<PlaceDto>(await client.PostAsJsonAsync("/api/places", new PlaceInput(At(7, "Ferretería"), true), RutasApp.Json));
        var results = await Read<GeocodeResult[]>(await client.PostAsJsonAsync("/api/geocode",
            new GeocodeInput(["-34.5, -68.25", "ferretería", "Lavalle 130", " ", "Calle inexistente 1"], null, null)));

        Assert.Equal(4, results.Length);
        Assert.Equal(-68.25, results[0].Spot!.Lng);
        Assert.Equal("Ferretería", results[1].Spot!.Name);
        Assert.True(results[2].Spot!.Precise);
        Assert.Null(results[3].Spot);
        Assert.Equal("Ferretería", (await Read<TripDto>(await client.PostAsJsonAsync("/api/trips", new NewTripInput("Otra")))).Start!.Name);
    }

    [Fact]
    public async Task Forgets_old_google_coordinates_but_not_the_ones_placed_by_hand()
    {
        using var app = new RutasApp();
        var client = await app.SignedIn();
        var google = (await Read<GeocodeResult[]>(await client.PostAsJsonAsync("/api/geocode", new GeocodeInput(["Lavalle 130"], null, null))))[0].Spot!;
        var trip = await NewTrip(client, returnToStart: false, 10);
        await client.PostAsJsonAsync($"/api/trips/{trip.Id}/stops", new[] { google }, RutasApp.Json);

        var spots = await app.WithDb(async db =>
        {
            await Maintenance.Forget(db, DateTime.UtcNow.AddDays(31), default);
            return await db.Stops.AsNoTracking().OrderBy(s => s.Position).ToListAsync();
        });
        Assert.NotNull(spots[0].Spot.Lat);
        Assert.Null(spots[1].Spot.Lat);
        Assert.Equal(2, (await Optimize(client, trip.Id)).Stops.Count(s => s.Spot.Lat is not null)); // Looked up again.
    }

    [Fact]
    public async Task Reads_googles_answers_and_asks_for_the_right_things()
    {
        var asked = new List<string>();
        using var app = new RutasApp(google: request =>
        {
            var body = request.Content is null ? "" : request.Content.ReadAsStringAsync().Result;
            asked.Add($"{request.RequestUri} {body}");
            if (request.RequestUri!.Host == "routes.googleapis.com")
                return """
                    [{"originIndex":0,"destinationIndex":0,"status":{},"condition":"ROUTE_EXISTS","distanceMeters":900,"duration":"90s"},
                     {"originIndex":0,"destinationIndex":1,"status":{},"condition":"ROUTE_EXISTS","distanceMeters":100,"duration":"10s"},
                     {"originIndex":1,"destinationIndex":0,"status":{},"condition":"ROUTE_EXISTS","duration":"0s"},
                     {"originIndex":1,"destinationIndex":1,"status":{},"condition":"ROUTE_NOT_FOUND"},
                     {"originIndex":2,"destinationIndex":0,"status":{},"condition":"ROUTE_EXISTS","distanceMeters":800,"duration":"80s"},
                     {"originIndex":2,"destinationIndex":1,"status":{},"condition":"ROUTE_EXISTS","duration":"0s"}]
                    """;
            if (request.RequestUri.AbsolutePath.Contains("geocode"))
                return """
                    {"status":"OK","results":[{"formatted_address":"Lavalle, San Rafael","place_id":"abc","partial_match":true,
                     "geometry":{"location":{"lat":-34.61,"lng":-68.34},"location_type":"ROOFTOP"}}]}
                    """;
            if (request.RequestUri.AbsolutePath.EndsWith(":autocomplete"))
                return """
                    {"suggestions":[{"placePrediction":{"placeId":"abc","text":{"text":"Lavalle 130, San Rafael"},
                     "structuredFormat":{"mainText":{"text":"Lavalle 130"},"secondaryText":{"text":"San Rafael"}}}}]}
                    """;
            return """{"id":"abc","formattedAddress":"Lavalle 130, San Rafael","location":{"latitude":-34.61,"longitude":-68.34}}""";
        });
        var client = await app.SignedIn();

        var suggestion = Assert.Single(await Read<Suggestion[]>(await client.PostAsJsonAsync("/api/search", new SearchInput("Lavalle", "ses", null, null))));
        Assert.Equal(new Suggestion("abc", "Lavalle 130", "San Rafael"), suggestion);
        var spot = await Read<SpotDto>(await client.PostAsJsonAsync("/api/resolve", new ResolveInput("abc", "ses", "Lavalle 130")));
        Assert.Equal((-34.61, -68.34), (spot.Lat, spot.Lng));
        var pasted = await Read<GeocodeResult[]>(await client.PostAsJsonAsync("/api/geocode", new GeocodeInput(["Lavalle 9999"], null, null)));
        Assert.False(pasted[0].Spot!.Precise);

        var trip = await Optimize(client, (await NewTrip(client, returnToStart: false, 10, 20)).Id);
        Assert.Equal(["Cuadra 20", "Cuadra 10"], Names(trip));
        Assert.Equal([100, 800], trip.Stops.Select(s => s.LegMeters!.Value));
        Assert.Contains(asked, a => a.Contains("computeRouteMatrix") && a.Contains("TRAFFIC_UNAWARE") && a.Contains("DRIVE"));
        Assert.Contains(asked, a => a.Contains("places/abc") && a.Contains("sessionToken=ses"));
    }
}

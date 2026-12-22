using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using QuorraRutas.Web.Data;

namespace QuorraRutas.Web.Maps;

public static class MapServices
{
    public const string Autocomplete = "autocomplete";
    public const string Details = "details";
    public const string Geocoding = "geocoding";
    public const string Matrix = "matrix";
    public const string Map = "map";

    public static readonly string[] All = [Autocomplete, Details, Geocoding, Matrix, Map];

    public static string Label(string service) => service switch
    {
        Autocomplete => "las sugerencias al escribir",
        Details => "la ubicación de lugares elegidos",
        Geocoding => "las direcciones pegadas",
        Matrix => "el cálculo de distancias",
        Map => "el dibujo del mapa",
        _ => service,
    };
}

/// <summary>
/// Counts every billable use before it happens, so that the free cap is never exceeded.
/// A failed request still counts: better to stop early than to be charged.
/// </summary>
public class UsageMeter(IServiceScopeFactory scopes, IOptions<RutasOptions> options, TimeProvider clock)
{
    // Google bills by calendar month in its own time zone.
    private static readonly TimeZoneInfo BillingZone = TimeZoneInfo.FindSystemTimeZoneById("America/Los_Angeles");

    public string Month => TimeZoneInfo.ConvertTime(clock.GetUtcNow(), BillingZone).ToString("yyyy-MM", CultureInfo.InvariantCulture);

    public async Task Spend(string service, int amount, CancellationToken ct)
    {
        var limit = options.Value.EffectiveLimit;
        if (amount > limit) throw new LimitReachedException(service);
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RutasDb>();
        // One statement, so two requests at once cannot both take the last uses.
        var changed = await db.Database.ExecuteSqlAsync($"""
            INSERT INTO Usage (Month, Service, Count) VALUES ({Month}, {service}, {amount})
            ON CONFLICT (Month, Service) DO UPDATE SET Count = Count + {amount} WHERE Count + {amount} <= {limit}
            """, ct);
        if (changed == 0) throw new LimitReachedException(service);
    }
}

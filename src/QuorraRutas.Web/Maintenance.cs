using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using QuorraRutas.Web.Data;
using QuorraRutas.Web.Maps;

namespace QuorraRutas.Web;

/// <summary>Once a day: forgets what Google does not let us keep, and saves a copy of the database.</summary>
public class Maintenance(IServiceScopeFactory scopes, IOptions<RutasOptions> options, TimeProvider clock, ILogger<Maintenance> logger)
    : BackgroundService
{
    private const int CopiesKept = 14;

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(24), clock);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<RutasDb>();
                await Forget(db, clock.GetUtcNow().UtcDateTime, stop);
                await Backup(db, stop);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                logger.LogError(e, "Falló el mantenimiento diario");
            }
        }
        while (await timer.WaitForNextTickAsync(stop));
    }

    public static async Task Forget(RutasDb db, DateTime now, CancellationToken ct)
    {
        var trips = await db.Trips.Include(t => t.Stops).ToListAsync(ct);
        foreach (var trip in trips.Where(t => t.OptimizedAt < now - SpotLocator.Validity)) trip.ClearDistances();

        var spots = trips.SelectMany(t => t.Stops.Select(s => s.Spot).Append(t.Start)).OfType<Spot>()
            .Concat((await db.Places.ToListAsync(ct)).Select(p => p.Spot));
        foreach (var spot in spots.Where(s => s.Expired(now))) spot.Lat = spot.Lng = null;
        await db.SaveChangesAsync(ct);
    }

    private async Task Backup(RutasDb db, CancellationToken ct)
    {
        if (options.Value.BackupFolder is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, $"rutas-{clock.GetLocalNow().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.db");
        var partial = file + ".tmp";
        File.Delete(partial);
        await db.Database.ExecuteSqlAsync($"VACUUM INTO {partial}", ct);
        File.Move(partial, file, overwrite: true);
        foreach (var old in Directory.GetFiles(folder, "rutas-*.db").OrderDescending().Skip(CopiesKept)) File.Delete(old);
    }
}

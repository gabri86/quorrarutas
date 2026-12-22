using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace QuorraRutas.Web.Data;

public class RutasDb(DbContextOptions<RutasDb> options) : DbContext(options)
{
    public DbSet<Trip> Trips => Set<Trip>();
    public DbSet<Stop> Stops => Set<Stop>();
    public DbSet<SavedPlace> Places => Set<SavedPlace>();
    public DbSet<Usage> Usage => Set<Usage>();

    // SQLite forgets that dates are UTC, and the browser would take them as local time.
    protected override void ConfigureConventions(ModelConfigurationBuilder conventions) =>
        conventions.Properties<DateTime>().HaveConversion<UtcConverter>();

    private class UtcConverter() : ValueConverter<DateTime, DateTime>(d => d, d => DateTime.SpecifyKind(d, DateTimeKind.Utc));

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Trip>(trip =>
        {
            trip.OwnsOne(t => t.Start);
            trip.Ignore(t => t.Pending);
            trip.Property(t => t.OptimizeBy).HasConversion<string>();
            trip.HasMany(t => t.Stops).WithOne().HasForeignKey(s => s.TripId).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<Stop>(stop =>
        {
            stop.OwnsOne(s => s.Spot);
            stop.Navigation(s => s.Spot).IsRequired();
            stop.Property(s => s.Status).HasConversion<string>();
            stop.Property(s => s.Pin).HasConversion<string>();
        });
        model.Entity<SavedPlace>(place =>
        {
            place.OwnsOne(p => p.Spot);
            place.Navigation(p => p.Spot).IsRequired();
        });
        model.Entity<Usage>().HasKey(u => new { u.Month, u.Service });
    }
}

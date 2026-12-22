namespace QuorraRutas.Web.Data;

public enum OptimizeBy { Distance, Time }
public enum StopStatus { Pending, Done, Skipped }
public enum StopPin { None, First, Last }

/// <summary>A point on the map. Coordinates from Google may be kept for 30 days; the place id, forever.</summary>
public class Spot
{
    public required string Name { get; set; }
    public string Address { get; set; } = "";
    public string? PlaceId { get; set; }
    public double? Lat { get; set; }
    public double? Lng { get; set; }
    public DateTime LocatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>The user placed it, so the coordinates are theirs and never expire.</summary>
    public bool Manual { get; set; }

    /// <summary>False when the search only found something approximate, such as the street.</summary>
    public bool Precise { get; set; } = true;

    public Spot Copy() => (Spot)MemberwiseClone();
}

public class Trip
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public Spot? Start { get; set; }
    public bool ReturnToStart { get; set; } = true;
    public OptimizeBy OptimizeBy { get; set; }

    /// <summary>When the order was last calculated; null if something changed since.</summary>
    public DateTime? OptimizedAt { get; set; }
    public bool Approximate { get; set; }
    public int? ReturnMeters { get; set; }
    public int? ReturnSeconds { get; set; }
    public List<Stop> Stops { get; set; } = [];

    public IEnumerable<Stop> Pending => Stops.Where(s => s.Status == StopStatus.Pending).OrderBy(s => s.Position);

    /// <summary>Distances belong to one particular order: any change makes them wrong.</summary>
    public void ClearDistances()
    {
        OptimizedAt = null;
        Approximate = false;
        ReturnMeters = ReturnSeconds = null;
        foreach (var stop in Stops) stop.LegMeters = stop.LegSeconds = null;
    }
}

public class Stop
{
    public int Id { get; set; }
    public int TripId { get; set; }
    public int Position { get; set; }
    public required Spot Spot { get; set; }
    public StopStatus Status { get; set; }
    public StopPin Pin { get; set; }

    /// <summary>From the previous point to this one.</summary>
    public int? LegMeters { get; set; }
    public int? LegSeconds { get; set; }
}

public class SavedPlace
{
    public int Id { get; set; }
    public required Spot Spot { get; set; }
    public bool IsHome { get; set; }
}

public class Usage
{
    public required string Month { get; set; }
    public required string Service { get; set; }
    public int Count { get; set; }
}

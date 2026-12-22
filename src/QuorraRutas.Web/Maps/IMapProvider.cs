namespace QuorraRutas.Web.Maps;

public readonly record struct LatLng(double Lat, double Lng)
{
    public double MetersTo(LatLng other)
    {
        static double Rad(double degrees) => degrees * Math.PI / 180;
        var a = Math.Pow(Math.Sin(Rad(other.Lat - Lat) / 2), 2)
            + Math.Cos(Rad(Lat)) * Math.Cos(Rad(other.Lat)) * Math.Pow(Math.Sin(Rad(other.Lng - Lng) / 2), 2);
        return 2 * 6_371_000 * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }
}

public record Suggestion(string PlaceId, string Name, string Detail);
public record Located(string Address, string PlaceId, LatLng Point, bool Precise);

/// <summary>Null means there is no way to get there by car.</summary>
public record Leg(int Meters, int Seconds);

public interface IMapProvider
{
    Task<IReadOnlyList<Suggestion>> Suggest(string text, string session, LatLng? near, CancellationToken ct);
    Task<Located> Resolve(string placeId, string? session, CancellationToken ct);
    Task<Located?> Geocode(string text, LatLng? near, CancellationToken ct);
    Task<Leg?[,]> Matrix(IReadOnlyList<LatLng> origins, IReadOnlyList<LatLng> destinations, CancellationToken ct);
}

/// <summary>Something went wrong with a message meant for the user.</summary>
public class UserException(string message, int status = 400) : Exception(message)
{
    public int Status => status;
}

public class LimitReachedException(string service)
    : UserException($"Llegaste al tope gratuito de este mes para {MapServices.Label(service)}. Se renueva el mes que viene.", 429);

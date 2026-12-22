namespace QuorraRutas.Web;

public class RutasOptions
{
    /// <summary>Google's monthly free cap for each Essentials service.</summary>
    public const int FreeCap = 10_000;

    public string Password { get; set; } = "";
    public string DataFolder { get; set; } = "datos";
    public string? BackupFolder { get; set; }

    /// <summary>Used only by this server. Must never reach the browser.</summary>
    public string? GoogleServerKey { get; set; }

    /// <summary>Sent to the browser to draw the map. Restricted by domain in Google Cloud.</summary>
    public string? GoogleBrowserKey { get; set; }

    /// <summary>Invented addresses and straight-line distances, to try the app without Google.</summary>
    public bool Simulated { get; set; }

    public int MonthlyLimit { get; set; } = 9_000;
    public string Region { get; set; } = "ar";

    public int EffectiveLimit => Math.Clamp(MonthlyLimit, 0, FreeCap);
}

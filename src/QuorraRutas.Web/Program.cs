using System.Text.Json.Serialization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using QuorraRutas.Web;
using QuorraRutas.Web.Data;
using QuorraRutas.Web.Maps;
using QuorraRutas.Web.Trips;

var builder = WebApplication.CreateBuilder(args);
var services = builder.Services;

services.AddOptions<RutasOptions>().BindConfiguration("Rutas")
    .Validate(o => o.Password.Length >= 12, "Rutas__Password: poné una contraseña de 12 letras o más.")
    .Validate(o => o.Simulated || !string.IsNullOrWhiteSpace(o.GoogleServerKey),
        "Rutas__GoogleServerKey: falta la clave de Google. Para probar sin ella, usá Rutas__Simulated=true.")
    .ValidateOnStart();
var settings = builder.Configuration.GetSection("Rutas").Get<RutasOptions>() ?? new();
var data = Directory.CreateDirectory(Path.GetFullPath(settings.DataFolder)).FullName;

services.AddSingleton(TimeProvider.System);
services.AddDbContext<RutasDb>(db => db.UseSqlite($"Data Source={Path.Combine(data, "rutas.db")}"));
services.AddDataProtection().SetApplicationName("QuorraRutas").PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(data, "keys")));
services.AddSingleton<UsageMeter>();
services.AddScoped<TripPlanner>();
services.AddHostedService<Maintenance>();
if (settings.Simulated) services.AddScoped<IMapProvider, SimulatedMapProvider>();
else services.AddHttpClient<IMapProvider, GoogleMapProvider>(http => http.Timeout = TimeSpan.FromSeconds(20));
services.AddAccess();
services.ConfigureHttpJsonOptions(json => json.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
services.Configure<ForwardedHeadersOptions>(forwarded =>
{
    // The tunnel ends HTTPS; without this the session cookie would not be marked as secure.
    forwarded.ForwardedHeaders = ForwardedHeaders.XForwardedProto;
    forwarded.KnownIPNetworks.Clear();
    forwarded.KnownProxies.Clear();
});

var app = builder.Build();
_ = app.Services.GetRequiredService<IOptions<RutasOptions>>().Value;

using (var scope = app.Services.CreateScope())
    await scope.ServiceProvider.GetRequiredService<RutasDb>().Database.MigrateAsync();

app.UseForwardedHeaders();
app.UseExceptionHandler(handler => handler.Run(async context =>
{
    var error = context.Features.Get<IExceptionHandlerFeature>()?.Error;
    context.Response.StatusCode = error switch
    {
        UserException user => user.Status,
        BadHttpRequestException bad => bad.StatusCode,
        _ => 500,
    };
    await context.Response.WriteAsJsonAsync(new { error = error is UserException ? error.Message : "Algo falló. Probá de nuevo." });
}));
app.Use((context, next) =>
{
    var headers = context.Response.Headers;
    headers.XContentTypeOptions = "nosniff";
    headers.XFrameOptions = "DENY";
    // Google checks the domain the map is used from.
    headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    return next();
});
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    // Vite puts a hash in the name of everything under assets.
    OnPrepareResponse = file => file.Context.Response.Headers.CacheControl =
        file.Context.Request.Path.StartsWithSegments("/assets") ? "public, max-age=31536000, immutable" : "no-cache",
});
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => "ok");
app.MapAccess();
var api = app.MapGroup("/api").RequireAuthorization();
api.MapGet("/session", () => new { maxStops = TripPlanner.MaxStops, settings.Simulated });
api.MapTrips();
api.MapMaps();
app.Map("/api/{**rest}", () => Results.NotFound());
app.MapFallbackToFile("index.html");

app.Run();

public partial class Program;

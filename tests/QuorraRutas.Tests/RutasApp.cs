using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using QuorraRutas.Web.Data;

namespace QuorraRutas.Tests;

/// <summary>The whole server on an empty database, with simulated maps unless a test replaces Google's answers.</summary>
public sealed class RutasApp(int limit = 9000, Func<HttpRequestMessage, string>? google = null) : WebApplicationFactory<Program>
{
    public const string Password = "una-clave-de-prueba";
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private readonly string folder = Directory.CreateTempSubdirectory("rutas").FullName;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Production");
        builder.UseSetting("Rutas:Password", Password);
        builder.UseSetting("Rutas:DataFolder", folder);
        builder.UseSetting("Rutas:MonthlyLimit", limit.ToString());
        builder.UseSetting("Rutas:Simulated", (google is null).ToString());
        builder.UseSetting("Rutas:GoogleServerKey", "clave-del-servidor");
        builder.UseSetting("Rutas:GoogleBrowserKey", "clave-del-mapa");
        if (google is not null)
            builder.ConfigureTestServices(services => services.ConfigureHttpClientDefaults(http =>
                http.ConfigurePrimaryHttpMessageHandler(() => new FakeGoogle(google))));
    }

    public async Task<HttpClient> SignedIn()
    {
        var client = CreateClient();
        (await client.PostAsJsonAsync("/api/login", new { password = Password })).EnsureSuccessStatusCode();
        return client;
    }

    public async Task<T> WithDb<T>(Func<RutasDb, Task<T>> action)
    {
        await using var scope = Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<RutasDb>());
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(folder, true); } catch (IOException) { /* Windows may still hold the file. */ }
    }

    private class FakeGoogle(Func<HttpRequestMessage, string> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answer(request)) });
    }
}

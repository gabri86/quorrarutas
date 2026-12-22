using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Options;
using QuorraRutas.Web.Maps;

namespace QuorraRutas.Web;

public record LoginInput(string Password);

/// <summary>A single user with one password, set in the container's configuration.</summary>
public static class Access
{
    public const string LoginLimit = "login";
    private const string Stamp = "stamp";

    public static void AddAccess(this IServiceCollection services)
    {
        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(cookie =>
        {
            cookie.Cookie.Name = "rutas";
            cookie.Cookie.HttpOnly = true;
            cookie.Cookie.SameSite = SameSiteMode.Lax;
            cookie.ExpireTimeSpan = TimeSpan.FromDays(180);
            cookie.SlidingExpiration = true;
            cookie.Events.OnRedirectToLogin = context =>
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            };
            // Changing the password closes every open session.
            cookie.Events.OnValidatePrincipal = context =>
            {
                var password = context.HttpContext.RequestServices.GetRequiredService<IOptions<RutasOptions>>().Value.Password;
                if (context.Principal?.FindFirstValue(Stamp) != StampOf(password)) context.RejectPrincipal();
                return Task.CompletedTask;
            };
        });
        services.AddAuthorization();
        services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.AddPolicy(LoginLimit, context => RateLimitPartition.GetFixedWindowLimiter(
                // Behind the tunnel every request comes from the same address; Cloudflare says whose it is.
                context.Request.Headers["CF-Connecting-IP"].FirstOrDefault() ?? context.Connection.RemoteIpAddress?.ToString() ?? "",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(15) }));
        });
    }

    public static void MapAccess(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/login", async (LoginInput input, HttpContext http, IOptions<RutasOptions> options) =>
        {
            if (!CryptographicOperations.FixedTimeEquals(Hash(input.Password ?? ""), Hash(options.Value.Password)))
                throw new UserException("La contraseña no es correcta.", 403);
            var identity = new ClaimsIdentity([new Claim(Stamp, StampOf(options.Value.Password))], CookieAuthenticationDefaults.AuthenticationScheme);
            await http.SignInAsync(new ClaimsPrincipal(identity), new AuthenticationProperties { IsPersistent = true });
        }).RequireRateLimiting(LoginLimit);

        app.MapPost("/api/logout", (HttpContext http) => http.SignOutAsync());
    }

    private static byte[] Hash(string text) => SHA256.HashData(Encoding.UTF8.GetBytes(text));
    private static string StampOf(string password) => Convert.ToHexString(Hash("stamp:" + password));
}

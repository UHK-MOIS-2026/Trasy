using Microsoft.AspNetCore.DataProtection;

namespace Trasy.Api.Shared;

/// <summary>Settings that let a separately hosted frontend (Blazor WASM dev server, container) talk to the API.</summary>
public static class FrontendSetup
{
    /// <summary>
    /// CORS with credentials, so the browser sends the Identity auth cookie on cross-origin calls.
    /// Origins come from Cors:AllowedOrigins; with Cors:AllowAnyLocalhost (Development) any http(s)://localhost:port is allowed.
    /// </summary>
    public static IServiceCollection AddFrontendCors(this IServiceCollection services, IConfiguration configuration)
    {
        var allowedOrigins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
        var allowAnyLocalhost = configuration.GetValue("Cors:AllowAnyLocalhost", false);

        return services.AddCors(o => o.AddDefaultPolicy(policy => policy
            .SetIsOriginAllowed(origin =>
                allowedOrigins.Contains(origin, StringComparer.OrdinalIgnoreCase) ||
                (allowAnyLocalhost && Uri.TryCreate(origin, UriKind.Absolute, out var uri) && uri.IsLoopback))
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials()));
    }

    /// <summary>
    /// Persists Data Protection keys (they encrypt auth cookies and tokens) to DataProtection:KeysPath when set,
    /// so a recreated container doesn't log everybody out. Without it the ASP.NET Core default location is used.
    /// </summary>
    public static IServiceCollection AddPersistentDataProtection(this IServiceCollection services, IConfiguration configuration)
    {
        var keysPath = configuration["DataProtection:KeysPath"];
        if (!string.IsNullOrWhiteSpace(keysPath))
        {
            services.AddDataProtection()
                .SetApplicationName("Trasy")
                .PersistKeysToFileSystem(new DirectoryInfo(keysPath));
        }
        return services;
    }
}

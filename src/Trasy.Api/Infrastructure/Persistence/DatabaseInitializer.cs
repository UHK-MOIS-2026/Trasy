using Microsoft.EntityFrameworkCore;

namespace Trasy.Api.Infrastructure.Persistence;

public sealed class DatabaseOptions
{
    public const string Section = "Database";

    /// <summary>Apply pending EF Core migrations on startup (handy for dev and for docker compose).</summary>
    public bool ApplyMigrationsOnStartup { get; set; }

    /// <summary>Insert demo users, POIs, routes and ratings when the database is empty.</summary>
    public bool SeedDemoData { get; set; }
}

public static class DatabaseInitializer
{
    public static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<DatabaseOptions>(configuration.GetSection(DatabaseOptions.Section));
        services.AddAppDbContext();
        services.AddScoped<DemoDataSeeder>();
        services.AddHealthChecks().AddDbContextCheck<AppDbContext>();
        return services;
    }

    /// <summary>Registers only the DbContext; also used by tools (e.g. the OSM importer).</summary>
    public static IServiceCollection AddAppDbContext(this IServiceCollection services) =>
        // Connection string is resolved lazily so tests / containers can override it (ConnectionStrings__Default).
        services.AddDbContext<AppDbContext>((sp, options) => options
            .UseNpgsql(
                BuildConnectionString(sp.GetRequiredService<IConfiguration>()),
                npgsql => npgsql.UseNetTopologySuite())
            .UseSnakeCaseNamingConvention());

    public static string BuildConnectionString(IConfiguration configuration)
    {
        var connection = new Npgsql.NpgsqlConnectionStringBuilder(configuration.GetConnectionString("Default") ?? "");
        if (configuration["DatabaseConnectionPassword"] is { Length: > 0 } password)
            connection.Password = password;
        return connection.ConnectionString;
    }

    public static async Task InitializeDatabaseAsync(this WebApplication app)
    {
        var options = app.Configuration.GetSection(DatabaseOptions.Section).Get<DatabaseOptions>() ?? new();
        await using var scope = app.Services.CreateAsyncScope();

        if (options.ApplyMigrationsOnStartup || options.SeedDemoData)
        {
            await WaitForDatabaseAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>(), app.Logger);
        }
        if (options.ApplyMigrationsOnStartup)
        {
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
        }
        if (options.SeedDemoData)
        {
            await scope.ServiceProvider.GetRequiredService<DemoDataSeeder>().SeedAsync(CancellationToken.None);
        }
    }

    /// <summary>The database may still be starting (or container DNS settling); retry for ~30 s before giving up.</summary>
    private static async Task WaitForDatabaseAsync(AppDbContext db, ILogger logger)
    {
        const int attempts = 10;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await db.Database.OpenConnectionAsync();
                await db.Database.CloseConnectionAsync();
                return;
            }
            catch (Exception e) when (attempt < attempts && e is Npgsql.NpgsqlException or System.Net.Sockets.SocketException)
            {
                logger.LogWarning("Database not reachable yet ({Message}), retry {Attempt}/{Attempts} in 3 s",
                    e.Message, attempt, attempts - 1);
                await Task.Delay(TimeSpan.FromSeconds(3));
            }
        }
    }
}

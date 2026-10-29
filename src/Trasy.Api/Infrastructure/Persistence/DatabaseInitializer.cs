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
                sp.GetRequiredService<IConfiguration>().GetConnectionString("Default"),
                npgsql => npgsql.UseNetTopologySuite())
            .UseSnakeCaseNamingConvention());

    public static async Task InitializeDatabaseAsync(this WebApplication app)
    {
        var options = app.Configuration.GetSection(DatabaseOptions.Section).Get<DatabaseOptions>() ?? new();
        await using var scope = app.Services.CreateAsyncScope();

        if (options.ApplyMigrationsOnStartup)
        {
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
        }
        if (options.SeedDemoData)
        {
            await scope.ServiceProvider.GetRequiredService<DemoDataSeeder>().SeedAsync(CancellationToken.None);
        }
    }
}

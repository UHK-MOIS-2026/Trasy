using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Trasy.Api.Infrastructure.Persistence;
using Trasy.Api.Modules.Places.Osm;

// Imports POIs from an OSM .pbf extract into the Trasy database.
//   dotnet run -c Release --project tools/Trasy.OsmImport -- data/osm/czech-republic-latest.osm.pbf [--keep-demo-pois]
// Connection string: env ConnectionStrings__Default, otherwise the local dev database from compose.yaml.

const string DevConnectionString = "Host=localhost;Port=5433;Database=trasy;Username=trasy;Password=trasy";

var pbfPath = args.FirstOrDefault(a => !a.StartsWith("--"));
if (pbfPath is null || !File.Exists(pbfPath))
{
    Console.Error.WriteLine("Usage: Trasy.OsmImport <path-to-extract.osm.pbf> [--keep-demo-pois] [--keep-missing-osm-pois] [--no-migrate]");
    Console.Error.WriteLine(pbfPath is null ? "Missing path." : $"File not found: {pbfPath}");
    return 1;
}

var builder = Host.CreateApplicationBuilder();
builder.Configuration["ConnectionStrings:Default"] ??= DevConnectionString;
builder.Logging.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.Warning);
builder.Services.AddAppDbContext();
builder.Services.AddScoped<OsmPoiImporter>();

using var host = builder.Build();
await using var scope = host.Services.CreateAsyncScope();
var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Trasy.OsmImport");

var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
if (args.Contains("--no-migrate"))
{
    if ((await db.Database.GetPendingMigrationsAsync()).Any())
    {
        Console.Error.WriteLine("Pending migrations. Apply them through the deployment workflow before importing.");
        return 2;
    }
}
else
{
    await db.Database.MigrateAsync();
}

var stopwatch = Stopwatch.StartNew();
logger.LogInformation("Importing POIs from {Path}", Path.GetFullPath(pbfPath));
var result = await scope.ServiceProvider.GetRequiredService<OsmPoiImporter>().ImportPbfAsync(
    pbfPath, new OsmImportOptions(
        RemoveDemoPois: !args.Contains("--keep-demo-pois"),
        RemoveMissingOsmPois: !args.Contains("--keep-missing-osm-pois")), CancellationToken.None);
logger.LogInformation("Done in {Elapsed:mm\\:ss}: {Result}", stopwatch.Elapsed, result);
return 0;

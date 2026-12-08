using DotNet.Testcontainers.Images;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using Npgsql;
using Testcontainers.PostgreSql;
using Trasy.Api.Infrastructure.Persistence;
using Trasy.Api.Modules.Places;

namespace Trasy.Tests.Integration;

public class SupabasePostgisMigrationTests
{
    [Fact]
    public async Task Migrations_PreserveDataAndSpatialQueries_WhenPostgisIsInExtensionsSchema()
    {
        // The PostGIS image creates its default extension in public. A database
        // from template0 lets this test reproduce Supabase's extensions schema
        // without altering any existing database or extension.
        await using var container = new PostgreSqlBuilder(
            new DockerImage("postgis/postgis:17-3.5", new Platform("linux/amd64"))).Build();
        await container.StartAsync();

        await using (var admin = new NpgsqlConnection(container.GetConnectionString()))
        {
            await admin.OpenAsync();
            await using var createDatabase = new NpgsqlCommand("CREATE DATABASE trasy_extensions_test TEMPLATE template0", admin);
            await createDatabase.ExecuteNonQueryAsync();
        }

        var connection = new NpgsqlConnectionStringBuilder(container.GetConnectionString())
        {
            Database = "trasy_extensions_test",
            SearchPath = "public,extensions"
        }.ConnectionString;
        await using (var setup = new NpgsqlConnection(connection))
        {
            await setup.OpenAsync();
            await using var createExtension = new NpgsqlCommand(
                "CREATE SCHEMA extensions; CREATE EXTENSION postgis WITH SCHEMA extensions;", setup);
            await createExtension.ExecuteNonQueryAsync();
        }

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connection, npgsql => npgsql.UseNetTopologySuite())
            .UseSnakeCaseNamingConvention()
            .Options;
        var poiId = Guid.NewGuid();
        await using (var db = new AppDbContext(options))
        {
            await db.Database.MigrateAsync();
            db.Pois.Add(new Poi
            {
                Id = poiId,
                ExternalId = "test:extensions-schema",
                Name = "Test point",
                Category = PoiCategory.Viewpoint,
                Location = new Point(15.8328, 50.2092) { SRID = 4326 }
            });
            await db.SaveChangesAsync();
        }

        await using (var db = new AppDbContext(options))
        {
            // A further deployment may apply migrations again. The existing row
            // must survive, and translated geography distances must stay in metres.
            await db.Database.MigrateAsync();
            var nearby = new Point(15.8328, 50.2102) { SRID = 4326 };
            var result = await db.Pois.Where(p => p.Id == poiId)
                .Select(p => new { p.Name, Distance = p.Location.Distance(nearby) })
                .SingleAsync();
            Assert.Equal("Test point", result.Name);
            Assert.InRange(result.Distance, 100, 120);
            Assert.True(await db.Pois.AnyAsync(p => p.Id == poiId && p.Location.IsWithinDistance(nearby, 120)));
            Assert.False(await db.Pois.AnyAsync(p => p.Id == poiId && p.Location.IsWithinDistance(nearby, 100)));
        }
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using OsmSharp;
using OsmSharp.Tags;
using Trasy.Api.Infrastructure.Persistence;
using Trasy.Api.Modules.Places.Osm;

namespace Trasy.Tests.Integration;

/// <summary>Own database (class fixture) because the import replaces the demo POIs other tests rely on.</summary>
public class OsmImportTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Import_UpsertsRemovesStaleAndRelinksRoutes()
    {
        _ = factory.Server; // starts the app: migrations + demo seed
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var importer = new OsmPoiImporter(db, NullLogger<OsmPoiImporter>.Instance);
        var hk = DemoDataSeeder.HradecKraloveCenter;

        // First import: two POIs in the centre of Hradec Králové, where several seeded routes start.
        OsmGeo[] first =
        [
            Node(1, hk.Lat, hk.Lon, ("tourism", "viewpoint"), ("name", "Bílá věž")),
            Node(2, hk.Lat + 0.0005, hk.Lon, ("amenity", "cafe"), ("name", "Kavárna")),
        ];
        var result = await importer.ImportAsync(() => first, new OsmImportOptions(), default);

        Assert.Equal(2, result.Imported);
        Assert.False(await db.Pois.AnyAsync(p => p.ExternalId.StartsWith("demo:")));
        Assert.True(result.RouteLinks > 0);
        Assert.All(await db.RoutePois.Include(rp => rp.Poi).ToListAsync(),
            rp => Assert.StartsWith("osm:", rp.Poi.ExternalId));

        // Second import (fresher extract): node 1 renamed, node 2 deleted from OSM.
        OsmGeo[] second = [Node(1, hk.Lat, hk.Lon, ("tourism", "viewpoint"), ("name", "Bílá věž – ochoz"))];
        result = await importer.ImportAsync(() => second, new OsmImportOptions(RemoveDemoPois: false, RemoveMissingOsmPois: false), default);
        Assert.Equal(0, result.Removed);
        Assert.True(await db.Pois.AnyAsync(p => p.ExternalId == "osm:node/2"));
        Assert.True(await db.Pois.AnyAsync(p => p.Name == "Bílá věž – ochoz"));

        result = await importer.ImportAsync(() => second, new OsmImportOptions(), default);

        db.ChangeTracker.Clear();
        var pois = await db.Pois.ToListAsync();
        Assert.Equal(1, result.Removed);
        Assert.Equal("Bílá věž – ochoz", Assert.Single(pois).Name);
    }

    private static Node Node(long id, double lat, double lon, params (string Key, string Value)[] tags) => new()
    {
        Id = id,
        Latitude = lat,
        Longitude = lon,
        Tags = new TagsCollection(tags.Select(t => new Tag(t.Key, t.Value))),
    };
}

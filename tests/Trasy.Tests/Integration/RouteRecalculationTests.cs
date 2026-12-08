using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NetTopologySuite.Geometries;
using Trasy.Api.Infrastructure.Persistence;
using Trasy.Api.Modules.Places;
using Trasy.Api.Modules.RoutePlanning;
using Trasy.Api.Shared;

namespace Trasy.Tests.Integration;

[Collection(ApiCollection.Name)]
public class RouteRecalculationTests(ApiFactory factory)
{
    private static readonly GeoJsonLineString Original = new("LineString",
        [[15.8328,50.2092],[15.8262,50.2088],[15.8290,50.2121],[15.8331,50.2097],[15.8328,50.2092]]);

    [Fact]
    public async Task Recalculation_UsesDatabasePoisInOriginalTraversalOrder_AndDoesNotSave()
    {
        using var baseClient = factory.CreateClient();
        var (museum, tower) = await DemoStopIds();
        var generator = new RecordingGenerator();
        using var app = factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
        {
            services.RemoveAll<IWaypointRouteGenerator>();
            services.AddSingleton<IWaypointRouteGenerator>(generator);
        }));
        using var client = app.CreateClient();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var count = await db.Routes.CountAsync();

        var result = await client.PostAsJsonAsync("/api/planning/recalculate", new RecalculateRouteRequest(Original, [tower, museum], 3))
            .ReadAsync<RecalculateRouteResponse>();

        Assert.Equal([museum, tower], result.OrderedStopIds);
        Assert.Equal([museum, tower], result.Route.Pois.Take(2).Select(p => p.Id));
        Assert.Equal(3456, result.Route.DistanceMeters);
        Assert.Equal(2800, result.Route.DurationSeconds);
        Assert.Equal(23, result.Route.ElevationGainMeters);
        Assert.NotNull(generator.Request);
        Assert.Equal(generator.Request.Coordinates[0], generator.Request.Coordinates[^1]);
        Assert.Contains(generator.Request.Coordinates, c => c.Equals2D(new Coordinate(15.8262,50.2088)));
        Assert.Contains(generator.Request.Coordinates, c => c.Equals2D(new Coordinate(15.8331,50.2097)));
        Assert.InRange(generator.Request.Coordinates.Count, 5, 20);
        Assert.Equal(count, await db.Routes.CountAsync());
    }

    [Fact]
    public async Task MissingFarAwayOrDuplicateStops_AreRejectedBeforeRouting()
    {
        using var baseClient = factory.CreateClient();
        var (museum, _) = await DemoStopIds();
        using var scope = factory.Services.CreateScope();
        var far = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Pois.Where(p => p.ExternalId == "demo:rozhledna-chlum").Select(p => p.Id).SingleAsync();
        foreach (var ids in new[] { new[] { Guid.NewGuid() }, new[] { far }, new[] { museum, museum }, Array.Empty<Guid>() })
        {
            var response = await baseClient.PostAsJsonAsync("/api/planning/recalculate", new RecalculateRouteRequest(Original, ids, 3));
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
    }

    [Fact]
    public async Task InvalidGeometryDistancePreferencesAndStopCount_AreValidationErrors()
    {
        using var client = factory.CreateClient();
        var (museum, _) = await DemoStopIds();
        var invalid = new RecalculateRouteRequest[]
        {
            new(null!, [museum], 3), new(Original, null!, 3), new(Original, [museum], 0), new(Original, [museum], 201),
            new(new("LineString", [[15,50],[15.1,50.1],[15.2,50]]), [museum], 3),
            new(new("LineString", [[15,999],[15.1,50],[15,999]]), [museum], 3),
            new(new("LineString", Enumerable.Repeat(new[]{15d,50d},20_001).ToArray()), [museum], 3),
            new(Original, Enumerable.Range(0,11).Select(_ => Guid.NewGuid()).ToArray(), 3),
            new(Original, [museum], 3, ["unknown"]), new(Original, [museum], 3, [null!]),
        };
        foreach (var request in invalid)
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/planning/recalculate", request)).StatusCode);
    }

    [Fact]
    public async Task WithoutConfiguredRouting_RecalculationIsUnavailable()
    {
        using var client = factory.CreateClient();
        var (museum, _) = await DemoStopIds();
        var response = await client.PostAsJsonAsync("/api/planning/recalculate", new RecalculateRouteRequest(Original, [museum], 3));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task ProviderRouteThatSkipsAChosenStop_IsRejected()
    {
        using var baseClient = factory.CreateClient();
        var (museum, _) = await DemoStopIds();
        using var app = factory.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
        {
            s.RemoveAll<IWaypointRouteGenerator>();
            s.AddSingleton<IWaypointRouteGenerator>(new SkippingGenerator());
        }));
        using var client = app.CreateClient();
        Assert.Equal(HttpStatusCode.BadGateway,
            (await client.PostAsJsonAsync("/api/planning/recalculate", new RecalculateRouteRequest(Original, [museum], 3))).StatusCode);
    }

    [Fact]
    public async Task SelectedStop_IsKept_WhenOtherNearbyPoisExceedResponseLimit()
    {
        using var baseClient = factory.CreateClient();
        var (museum, _) = await DemoStopIds();
        using var scope = factory.Services.CreateScope();
        var selected = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Pois.AsNoTracking().SingleAsync(p => p.Id == museum);
        var near = Enumerable.Range(0, 55).Select(i => new NearbyPoi(new Poi
        {
            Id = Guid.NewGuid(), Name = $"Other {i}", ExternalId = $"fake:{i}", Category = PoiCategory.Food,
            Location = Geo.Point(50.2092, 15.8328),
        }, 0)).Append(new NearbyPoi(selected, 1)).ToArray();
        using var app = factory.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
        {
            s.RemoveAll<IWaypointRouteGenerator>();
            s.AddSingleton<IWaypointRouteGenerator>(new RecordingGenerator());
            s.RemoveAll<IPoiProvider>();
            s.AddSingleton<IPoiProvider>(new FixedNearbyPois(near));
        }));
        using var client = app.CreateClient();
        var result = await client.PostAsJsonAsync("/api/planning/recalculate", new RecalculateRouteRequest(Original, [museum], 3))
            .ReadAsync<RecalculateRouteResponse>();
        Assert.Equal(56, result.Route.PoiCount);
        Assert.Equal(50, result.Route.Pois.Count);
        Assert.Equal(museum, result.Route.Pois[0].Id);
    }

    private sealed class FixedNearbyPois(IReadOnlyList<NearbyPoi> pois) : IPoiProvider
    {
        public Task<IReadOnlyList<NearbyPoi>> FindNearRouteAsync(LineString route, double radius, CancellationToken ct) => Task.FromResult(pois);
    }

    private async Task<(Guid Museum, Guid Tower)> DemoStopIds()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var stops = await db.Pois.Where(p => p.ExternalId == "demo:muzeum-vychodnich-cech" || p.ExternalId == "demo:bila-vez").ToDictionaryAsync(p => p.ExternalId, p => p.Id);
        return (stops["demo:muzeum-vychodnich-cech"], stops["demo:bila-vez"]);
    }

    private sealed class RecordingGenerator : IWaypointRouteGenerator
    {
        public WaypointRouteRequest? Request;
        public Task<GeneratedRoute> GenerateThroughAsync(WaypointRouteRequest request, CancellationToken ct)
        {
            Request = request;
            return Task.FromResult(new GeneratedRoute(Geo.LineString(request.Coordinates), 3456, 2800, 23));
        }
    }
    private sealed class SkippingGenerator : IWaypointRouteGenerator
    {
        public Task<GeneratedRoute> GenerateThroughAsync(WaypointRouteRequest request, CancellationToken ct) =>
            Task.FromResult(new GeneratedRoute(Geo.LineString([new(15.8328,50.2092),new(15.834,50.2092),new(15.8328,50.2092)]), 300, 240, null));
    }
}

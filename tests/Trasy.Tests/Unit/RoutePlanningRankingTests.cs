using NetTopologySuite.Geometries;
using Trasy.Api.Modules.Places;
using Trasy.Api.Modules.RoutePlanning;
using Trasy.Api.Shared;

namespace Trasy.Tests.Unit;

/// <summary>Orchestration checks with fixed candidates/POIs; these do not test PostGIS proximity.</summary>
public class RoutePlanningRankingTests
{
    [Fact]
    public async Task Ranking_UsesAllPois_BeforeLimitingTheResponse()
    {
        var first = Route(15.8);
        var second = Route(15.9);
        var provider = new FixedPois(new()
        {
            [first.Geometry] = Pois(PoiCategory.Food, 50).Concat(Pois(PoiCategory.Nature, 20)).ToArray(),
            [second.Geometry] = Pois(PoiCategory.Nature, 1),
        });
        var service = new RoutePlanningService(new FixedGenerator([second, first]), provider);

        var candidates = await service.GenerateAsync(Request(), default);

        Assert.Equal(first.Geometry.Coordinates.Select(c => Math.Round(c.X, 6)), candidates[0].Geometry.Coordinates.Select(c => c[0]));
        Assert.Equal(1, candidates[0].Rank);
        Assert.Equal(70, candidates[0].PoiCount);
        Assert.Equal(50, candidates[0].Pois.Count);
        Assert.True(candidates[0].Score > candidates[1].Score);
    }

    [Fact]
    public async Task Response_ListsPreferredCategoriesFirst_WhenNearerPoisWouldFillTheLimit()
    {
        var route = Route(15.8);
        // 50 cafés are all nearer than any nature POI; without prioritising, the response would contain no nature at all.
        var pois = Pois(PoiCategory.Food, 50).Concat(Pois(PoiCategory.Nature, 20, firstDistance: 100)).ToArray();
        var service = new RoutePlanningService(new FixedGenerator([route]), new FixedPois(new() { [route.Geometry] = pois }));

        var candidate = (await service.GenerateAsync(Request(), default)).Single();

        Assert.Equal(70, candidate.PoiCount);
        Assert.Equal(50, candidate.Pois.Count);
        Assert.All(candidate.Pois.Take(20), poi => Assert.Equal(PoiCategory.Nature, poi.Category));
        Assert.All(candidate.Pois.Skip(20), poi => Assert.Equal(PoiCategory.Food, poi.Category));
        // Nearest first within each group.
        Assert.Equal(candidate.Pois.Take(20).Select(p => p.DistanceFromRouteMeters).Order(), candidate.Pois.Take(20).Select(p => p.DistanceFromRouteMeters));
        Assert.Equal(candidate.Pois.Skip(20).Select(p => p.DistanceFromRouteMeters).Order(), candidate.Pois.Skip(20).Select(p => p.DistanceFromRouteMeters));
    }

    [Fact]
    public async Task Response_KeepsNearestFirst_WithoutPreferences()
    {
        var route = Route(15.8);
        var pois = Pois(PoiCategory.Food, 50).Concat(Pois(PoiCategory.Nature, 20, firstDistance: 100)).ToArray();
        var service = new RoutePlanningService(new FixedGenerator([route]), new FixedPois(new() { [route.Geometry] = pois }));

        var candidate = (await service.GenerateAsync(Request() with { Preferences = [] }, default)).Single();

        Assert.All(candidate.Pois, poi => Assert.Equal(PoiCategory.Food, poi.Category));
    }

    [Fact]
    public async Task Ranking_UsesUnroundedScore_WhenDisplayedScoresTie()
    {
        var lower = Route(15.8);
        var higher = Route(15.9);
        var service = new RoutePlanningService(new FixedGenerator([lower, higher]), new FixedPois(new()
        {
            [lower.Geometry] = Pois(PoiCategory.Nature, 100),
            [higher.Geometry] = Pois(PoiCategory.Nature, 101),
        }));

        var candidates = await service.GenerateAsync(Request(), default);

        Assert.Equal(candidates[0].Score, candidates[1].Score);
        Assert.Equal(higher.Geometry.Coordinates.Select(c => Math.Round(c.X, 6)), candidates[0].Geometry.Coordinates.Select(c => c[0]));
    }

    [Fact]
    public async Task NullPreference_IsReportedAsInvalidInput()
    {
        var service = new RoutePlanningService(new FixedGenerator([]), new FixedPois(new()));
        var request = Request() with { Preferences = [PoiCategory.Nature, null!] };

        var error = await Assert.ThrowsAsync<DomainValidationException>(() => service.GenerateAsync(request, default));

        Assert.Contains("preferences", error.Errors.Keys);
    }

    [Fact]
    public async Task InvalidGeneratedDistance_IsReportedAsProviderFailure()
    {
        var route = Route(15.8) with { DistanceMeters = 0 };
        var service = new RoutePlanningService(new FixedGenerator([route]), new FixedPois(new()));
        await Assert.ThrowsAsync<ExternalServiceException>(() => service.GenerateAsync(Request(), default));
    }

    private static GenerateRoutesRequest Request() => new(new(50, 15), ActivityType.Hiking, 10, [PoiCategory.Nature], 2);
    private static GeneratedRoute Route(double lon) => new(
        Geo.LineString([new Coordinate(lon, 50), new Coordinate(lon + .01, 50.01), new Coordinate(lon, 50)]), 10_000, 7200, null);
    private static NearbyPoi[] Pois(string category, int count, int firstDistance = 0) => Enumerable.Range(0, count).Select(i => new NearbyPoi(new Poi
    {
        Id = Guid.NewGuid(), ExternalId = $"test:{category}:{i}", Name = $"{category} {i}", Category = category,
        Location = Geo.Point(50, 15),
    }, firstDistance + i)).ToArray();

    private sealed class FixedGenerator(IReadOnlyList<GeneratedRoute> routes) : IRouteGenerator
    {
        public Task<IReadOnlyList<GeneratedRoute>> GenerateLoopsAsync(RouteGenerationRequest request, CancellationToken ct) => Task.FromResult(routes);
    }
    private sealed class FixedPois(Dictionary<LineString, IReadOnlyList<NearbyPoi>> pois) : IPoiProvider
    {
        public Task<IReadOnlyList<NearbyPoi>> FindNearRouteAsync(LineString route, double radius, CancellationToken ct) =>
            Task.FromResult(pois[route]);
    }
}

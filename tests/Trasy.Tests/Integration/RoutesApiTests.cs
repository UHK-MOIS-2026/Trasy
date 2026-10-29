using System.Net;
using System.Net.Http.Json;
using Trasy.Api.Infrastructure.Persistence;
using Trasy.Api.Modules.Community;
using Trasy.Api.Modules.RoutePlanning;
using Trasy.Api.Shared;
using static System.FormattableString;

namespace Trasy.Tests.Integration;

[Collection(ApiCollection.Name)]
public class RoutesApiTests(ApiFactory factory)
{
    private static readonly GeoPoint Hk = DemoDataSeeder.HradecKraloveCenter;

    [Fact]
    public async Task PublicSearch_ReturnsSeededRoutesSortedByRating_WithoutPrivateOnes()
    {
        var routes = await factory.CreateClient()
            .GetAsync(Invariant($"/api/routes/public?lat={Hk.Lat}&lon={Hk.Lon}&radiusKm=10"))
            .ReadAsync<List<RouteSummaryDto>>();

        Assert.NotEmpty(routes);
        Assert.All(routes, r => Assert.True(r.IsPublic));
        Assert.DoesNotContain(routes, r => r.Name == "Moje procházka centrem");
        Assert.Equal(routes.OrderByDescending(r => r.AverageRating ?? 0).Select(r => r.Id), routes.Select(r => r.Id));
        Assert.All(routes, r => Assert.InRange(r.DistanceFromSearchOriginMeters!.Value, 0, 10_000));
    }

    [Fact]
    public async Task PublicSearch_FiltersByActivityLengthAndRadius()
    {
        var client = factory.CreateClient();

        var cycling = await client
            .GetAsync(Invariant($"/api/routes/public?lat={Hk.Lat}&lon={Hk.Lon}&activity=Cycling&maxLengthKm=35"))
            .ReadAsync<List<RouteSummaryDto>>();
        var farAway = await client
            .GetAsync("/api/routes/public?lat=49.1951&lon=16.6068&radiusKm=10") // Brno
            .ReadAsync<List<RouteSummaryDto>>();

        Assert.NotEmpty(cycling);
        Assert.All(cycling, r =>
        {
            Assert.Equal(ActivityType.Cycling, r.ActivityType);
            Assert.True(r.DistanceMeters <= 35_000);
        });
        Assert.Empty(farAway);
    }

    [Fact]
    public async Task GenerateSaveRateFavorite_EndToEnd()
    {
        var author = await factory.RegisterAndLoginAsync();
        var other = await factory.CreateAuthenticatedClientAsync(DemoDataSeeder.DemoUserEmail);

        // 1. Generate candidates; POIs come from PostGIS (seeded around Hradec Králové).
        var candidates = await author.PostAsJsonAsync("/api/planning/generate",
                new GenerateRoutesRequest(Hk, ActivityType.Hiking, 15, ["nature", "historic"]), ApiFactory.Json)
            .ReadAsync<List<RouteCandidateDto>>();
        Assert.Equal(3, candidates.Count);
        Assert.Equal(candidates.OrderByDescending(c => c.Score).Select(c => c.Score), candidates.Select(c => c.Score));
        var best = candidates[0];
        Assert.NotEmpty(best.Pois);

        // 2. Save the best candidate as a public route.
        var saved = await author.PostAsJsonAsync("/api/routes",
                new SaveRouteRequest("Test loop", null, best.ActivityType, best.Geometry,
                    best.DistanceMeters, best.DurationSeconds, IsPublic: true), ApiFactory.Json)
            .ReadAsync<RouteDetailDto>();
        Assert.Equal(best.Pois.Select(p => p.Id).Order(), saved.Pois.Select(p => p.Id).Order());
        Assert.Equal(Hk.Lat, saved.Start.Lat, precision: 6);

        // 3. Another user rates (twice -> upsert) and favorites it.
        (await other.PutAsJsonAsync($"/api/routes/{saved.Id}/rating", new RateRouteRequest(2))).EnsureSuccessStatusCode();
        (await other.PutAsJsonAsync($"/api/routes/{saved.Id}/rating", new RateRouteRequest(4))).EnsureSuccessStatusCode();
        (await other.PutAsync($"/api/routes/{saved.Id}/favorite", null)).EnsureSuccessStatusCode();
        (await other.PutAsync($"/api/routes/{saved.Id}/favorite", null)).EnsureSuccessStatusCode();

        var seenByOther = await other.GetAsync($"/api/routes/{saved.Id}").ReadAsync<RouteDetailDto>();
        Assert.Equal(4, seenByOther.AverageRating);
        Assert.Equal(1, seenByOther.RatingCount);
        Assert.Equal(4, seenByOther.MyRating);
        Assert.True(seenByOther.IsFavorite);

        var favorites = await other.GetAsync("/api/favorites").ReadAsync<List<RouteSummaryDto>>();
        Assert.Contains(favorites, f => f.Id == saved.Id);

        // 4. Owner unpublishes -> it disappears for others, including their favorites.
        (await author.PatchAsJsonAsync($"/api/routes/{saved.Id}", new UpdateRouteRequest(IsPublic: false)))
            .EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/routes/{saved.Id}")).StatusCode);
        favorites = await other.GetAsync("/api/favorites").ReadAsync<List<RouteSummaryDto>>();
        Assert.DoesNotContain(favorites, f => f.Id == saved.Id);
        Assert.Equal(HttpStatusCode.OK, (await author.GetAsync($"/api/routes/{saved.Id}")).StatusCode);

        // 5. Owner deletes it.
        Assert.Equal(HttpStatusCode.NoContent, (await author.DeleteAsync($"/api/routes/{saved.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await author.GetAsync($"/api/routes/{saved.Id}")).StatusCode);
    }

    [Fact]
    public async Task Rating_IsValidated()
    {
        var author = await factory.RegisterAndLoginAsync();
        var other = await factory.RegisterAndLoginAsync();
        var route = await SaveSimpleRouteAsync(author, isPublic: true);

        var outOfRange = await other.PutAsJsonAsync($"/api/routes/{route.Id}/rating", new RateRouteRequest(6));
        var ownRoute = await author.PutAsJsonAsync($"/api/routes/{route.Id}/rating", new RateRouteRequest(5));

        Assert.Equal(HttpStatusCode.BadRequest, outOfRange.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, ownRoute.StatusCode);
    }

    [Fact]
    public async Task OnlyOwner_CanSeePrivateRoute_AndModifyRoute()
    {
        var author = await factory.RegisterAndLoginAsync();
        var other = await factory.RegisterAndLoginAsync();
        var privateRoute = await SaveSimpleRouteAsync(author, isPublic: false);
        var publicRoute = await SaveSimpleRouteAsync(author, isPublic: true);

        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/routes/{privateRoute.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await factory.CreateClient().GetAsync($"/api/routes/{privateRoute.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PutAsync($"/api/routes/{privateRoute.Id}/favorite", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await other.PatchAsJsonAsync($"/api/routes/{publicRoute.Id}", new UpdateRouteRequest(Name: "Hacked"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.DeleteAsync($"/api/routes/{publicRoute.Id}")).StatusCode);

        var mine = await author.GetAsync("/api/routes/mine").ReadAsync<List<RouteSummaryDto>>();
        Assert.Equal([publicRoute.Id, privateRoute.Id], mine.Select(r => r.Id));
    }

    [Fact]
    public async Task ProtectedEndpoints_RequireAuthentication_AndInvalidInputReturns400()
    {
        var anonymous = factory.CreateClient();
        var user = await factory.RegisterAndLoginAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/routes/mine")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await user.PostAsJsonAsync("/api/routes",
            new SaveRouteRequest("", null, ActivityType.Hiking, new GeoJsonLineString("Point", [[15.8, 50.2]])),
            ApiFactory.Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await anonymous.PostAsJsonAsync("/api/planning/generate",
            new GenerateRoutesRequest(Hk, ActivityType.Hiking, 10, ["unicorns"]), ApiFactory.Json)).StatusCode);
    }

    private static Task<RouteDetailDto> SaveSimpleRouteAsync(HttpClient client, bool isPublic) =>
        client.PostAsJsonAsync("/api/routes",
                new SaveRouteRequest("Simple", null, ActivityType.Cycling,
                    new GeoJsonLineString("LineString", [[15.8328, 50.2092], [15.85, 50.22], [15.8328, 50.2092]]),
                    IsPublic: isPublic),
                ApiFactory.Json)
            .ReadAsync<RouteDetailDto>();
}

using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Trasy.Api.Infrastructure.Persistence;
using Trasy.Api.Modules.Community;
using Trasy.Api.Modules.Identity;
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

        var hiking = await client
            .GetAsync(Invariant($"/api/routes/public?lat={Hk.Lat}&lon={Hk.Lon}&activity=Hiking&maxLengthKm=15"))
            .ReadAsync<List<RouteSummaryDto>>();
        var farAway = await client
            .GetAsync("/api/routes/public?lat=49.1951&lon=16.6068&radiusKm=10") // Brno
            .ReadAsync<List<RouteSummaryDto>>();

        Assert.NotEmpty(hiking);
        Assert.All(hiking, r =>
        {
            Assert.Equal(ActivityType.Hiking, r.ActivityType);
            Assert.True(r.DistanceMeters <= 15_000);
        });
        Assert.Empty(farAway);
    }

    [Fact]
    public async Task PublicAuthorName_UsesOnlyTheOptionalDisplayName()
    {
        using var author = await factory.RegisterAndLoginAsync();
        using var anonymous = factory.CreateClient();
        var saved = await SaveSimpleRouteAsync(author, true);
        var search = Invariant($"/api/routes/public?lat={Hk.Lat}&lon={Hk.Lon}&sort=Newest");

        async Task AssertPublicAuthorNameAsync(string expected)
        {
            var detail = await anonymous.GetAsync($"/api/routes/{saved.Id}").ReadAsync<RouteDetailDto>();
            var routes = await anonymous.GetAsync(search).ReadAsync<List<RouteSummaryDto>>();
            Assert.Equal(expected, detail.OwnerName);
            Assert.Equal(expected, Assert.Single(routes, route => route.Id == saved.Id).OwnerName);
        }

        await AssertPublicAuthorNameAsync("Uživatel");

        using var response = await author.PutAsJsonAsync("/api/users/me", new UpdateProfileRequest("Turista"));
        response.EnsureSuccessStatusCode();
        await AssertPublicAuthorNameAsync("Turista");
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

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    [InlineData(100)]
    public async Task UnsupportedNumericActivity_IsRejectedByPlanningSavingAndSearch(int unsupported)
    {
        var anonymous = factory.CreateClient();
        var user = await factory.RegisterAndLoginAsync();
        var activity = (ActivityType)unsupported;
        var geometry = new GeoJsonLineString("LineString", [[15.8328, 50.2092], [15.85, 50.22], [15.8328, 50.2092]]);

        Assert.Equal(HttpStatusCode.BadRequest, (await anonymous.PostAsJsonAsync("/api/planning/generate",
            new GenerateRoutesRequest(Hk, activity, 10), ApiFactory.Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await user.PostAsJsonAsync("/api/routes",
            new SaveRouteRequest("Unsupported activity", null, activity, geometry), ApiFactory.Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await anonymous.GetAsync(
            Invariant($"/api/routes/public?lat={Hk.Lat}&lon={Hk.Lon}&activity={unsupported}"))).StatusCode);
    }

    [Fact]
    public async Task HistoricalUnsupportedRoutes_AreHiddenWithoutChangingStoredDataOrAssociations()
    {
        var author = await factory.RegisterAndLoginAsync();
        var viewer = await factory.CreateAuthenticatedClientAsync(DemoDataSeeder.DemoUserEmail);
        var saved = await SaveSimpleRouteAsync(author, true);
        Assert.Equal(HttpStatusCode.NoContent, (await viewer.PutAsync($"/api/routes/{saved.Id}/favorite", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await viewer.PutAsJsonAsync($"/api/routes/{saved.Id}/rating", new { value = 4 })).StatusCode);

        // Simulate pre-existing data with a no-longer-supported enum string; never reinterpret or delete it.
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE routes SET activity_type = {"Unsupported"} WHERE id = {saved.Id}");

        Assert.Equal(HttpStatusCode.NotFound, (await author.GetAsync($"/api/routes/{saved.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await factory.CreateClient().GetAsync($"/api/routes/{saved.Id}")).StatusCode);
        var mine = await author.GetAsync("/api/routes/mine").ReadAsync<List<RouteSummaryDto>>();
        var publicRoutes = await factory.CreateClient().GetAsync(
            Invariant($"/api/routes/public?lat={Hk.Lat}&lon={Hk.Lon}")).ReadAsync<List<RouteSummaryDto>>();
        var favorites = await viewer.GetAsync("/api/favorites").ReadAsync<List<RouteSummaryDto>>();
        Assert.DoesNotContain(mine, r => r.Id == saved.Id);
        Assert.DoesNotContain(publicRoutes, r => r.Id == saved.Id);
        Assert.DoesNotContain(favorites, r => r.Id == saved.Id);

        Assert.Equal(HttpStatusCode.NotFound, (await author.PatchAsJsonAsync($"/api/routes/{saved.Id}", new { name = "Changed" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await author.DeleteAsync($"/api/routes/{saved.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await viewer.PutAsJsonAsync($"/api/routes/{saved.Id}/rating", new { value = 5 })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await viewer.PutAsync($"/api/routes/{saved.Id}/favorite", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await viewer.DeleteAsync($"/api/routes/{saved.Id}/favorite")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await viewer.DeleteAsync($"/api/routes/{saved.Id}/rating")).StatusCode);

        Assert.False(await db.Routes.AnyAsync(r => r.Id == saved.Id));
        Assert.False(await db.Favorites.AnyAsync(f => f.RouteId == saved.Id));
        Assert.False(await db.Ratings.AnyAsync(r => r.RouteId == saved.Id));
        Assert.False(await db.RoutePois.AnyAsync(p => p.RouteId == saved.Id));
        Assert.Equal("Unsupported", await db.Database.SqlQuery<string>(
            $"SELECT activity_type AS \"Value\" FROM routes WHERE id = {saved.Id}").SingleAsync());
        Assert.Equal("Simple", await db.Routes.IgnoreQueryFilters().Where(r => r.Id == saved.Id).Select(r => r.Name).SingleAsync());
        Assert.Equal(1, await db.Favorites.IgnoreQueryFilters().CountAsync(f => f.RouteId == saved.Id));
        Assert.Equal(4, await db.Ratings.IgnoreQueryFilters().Where(r => r.RouteId == saved.Id).Select(r => r.Value).SingleAsync());
        Assert.Equal(saved.PoiCount, await db.RoutePois.IgnoreQueryFilters().CountAsync(p => p.RouteId == saved.Id));
    }

    private static Task<RouteDetailDto> SaveSimpleRouteAsync(HttpClient client, bool isPublic) =>
        client.PostAsJsonAsync("/api/routes",
                new SaveRouteRequest("Simple", null, ActivityType.Hiking,
                    new GeoJsonLineString("LineString", [[15.8328, 50.2092], [15.85, 50.22], [15.8328, 50.2092]]),
                    IsPublic: isPublic),
                ApiFactory.Json)
            .ReadAsync<RouteDetailDto>();
}

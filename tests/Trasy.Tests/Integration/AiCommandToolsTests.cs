using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Trasy.Api.Infrastructure.Persistence;
using Trasy.Api.Modules.Ai;
using Trasy.Api.Modules.Community;
using Trasy.Api.Shared;

namespace Trasy.Tests.Integration;

[Collection(ApiCollection.Name)]
public class AiCommandToolsTests(ApiFactory factory)
{
    [Fact]
    public async Task AnonymousTools_SelectAndSearchAreReadable_ButEveryWriteRequiresIdentity()
    {
        using var client = factory.CreateClient();
        await using var transport = Transport(client);
        await using var mcp = await McpClient.CreateAsync(transport);
        var selected = await Call(mcp, "select_route", new Dictionary<string, object?>() { ["routeNumber"] = 2, ["candidateCount"] = 3 });
        Assert.Equal(1, selected.SelectedIndex);
        var search = await Call(mcp, "search_routes", SearchArguments());
        Assert.NotNull(search.Routes);
        Assert.All(search.Routes, route => Assert.True(route.IsPublic));

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var routeCount = await db.Routes.CountAsync();
        var bogusId = Guid.NewGuid();
        var writes = new (string Tool, Dictionary<string, object?> Args)[]
        {
            ("save_route", new Dictionary<string, object?>() { ["name"] = "Anonymous", ["route"] = JsonSerializer.SerializeToElement(Snapshot(), ApiFactory.Json) }),
            ("add_favorite", Id(bogusId)), ("remove_favorite", Id(bogusId)),
            ("remove_rating", Id(bogusId)), ("publish_route", Id(bogusId)),
            ("unpublish_route", Id(bogusId)), ("delete_route", Id(bogusId)),
            ("rate_route", new Dictionary<string, object?>() { ["routeId"] = bogusId, ["value"] = 5 }),
            ("rename_route", new Dictionary<string, object?>() { ["routeId"] = bogusId, ["name"] = "Forbidden" }),
        };
        foreach (var (tool, args) in writes)
            Assert.True((await mcp.CallToolAsync(tool, args)).IsError, tool);
        Assert.Equal(routeCount, await db.Routes.CountAsync());
        var tools = await mcp.ListToolsAsync();
        foreach (var tool in tools)
        {
            var properties = tool.JsonSchema.GetProperty("properties");
            Assert.False(properties.TryGetProperty("userId", out _));
            Assert.False(properties.TryGetProperty("ownerId", out _));
        }
    }

    [Fact]
    public async Task BearerIdentity_IsUsedForSaveFavoriteRatingAndOwnershipThroughActualMcpTransport()
    {
        using var owner = await factory.RegisterAndLoginAsync();
        using var visitor = await factory.RegisterAndLoginAsync();
        await using var ownerTransport = Transport(owner);
        await using var ownerMcp = await McpClient.CreateAsync(ownerTransport);
        await using var visitorTransport = Transport(visitor);
        await using var visitorMcp = await McpClient.CreateAsync(visitorTransport);

        var saved = await Call(ownerMcp, "save_route", new Dictionary<string, object?>()
        {
            ["name"] = "AI MCP test", ["route"] = JsonSerializer.SerializeToElement(Snapshot() with { IsPublic = true }, ApiFactory.Json),
        });
        Assert.NotNull(saved.Route);
        Assert.False(saved.Route.IsPublic); // A model/tool input cannot publish during save.
        var routeId = saved.Route.Id;
        Assert.True((await visitorMcp.CallToolAsync("add_favorite", Id(routeId))).IsError);
        Assert.True((await visitorMcp.CallToolAsync("delete_route", Id(routeId))).IsError);
        Assert.True((await visitorMcp.CallToolAsync("rename_route", new Dictionary<string, object?>() { ["routeId"] = routeId, ["name"] = "Stolen" })).IsError);

        var published = await Call(ownerMcp, "publish_route", Id(routeId));
        Assert.True(published.Route!.IsPublic);
        Assert.True((await visitorMcp.CallToolAsync("rename_route", new Dictionary<string, object?>() { ["routeId"] = routeId, ["name"] = "Still stolen" })).IsError);
        var favorite = await Call(visitorMcp, "add_favorite", Id(routeId));
        Assert.True(favorite.Route!.IsFavorite);
        var rated = await Call(visitorMcp, "rate_route", new Dictionary<string, object?>() { ["routeId"] = routeId, ["value"] = 4 });
        Assert.Equal(4, rated.Route!.MyRating);
        Assert.Null((await owner.GetAsync($"/api/routes/{routeId}").ReadAsync<RouteDetailDto>()).MyRating);
        Assert.True((await ownerMcp.CallToolAsync("rate_route", new Dictionary<string, object?>() { ["routeId"] = routeId, ["value"] = 4 })).IsError);
        Assert.True((await visitorMcp.CallToolAsync("rate_route", new Dictionary<string, object?>() { ["routeId"] = routeId, ["value"] = 6 })).IsError);
        Assert.Null((await Call(visitorMcp, "remove_rating", Id(routeId))).Route!.MyRating);
        Assert.False((await Call(visitorMcp, "remove_favorite", Id(routeId))).Route!.IsFavorite);
        Assert.Equal("Renamed by owner", (await Call(ownerMcp, "rename_route", new Dictionary<string, object?>()
        { ["routeId"] = routeId, ["name"] = "Renamed by owner" })).Route!.Name);
        Assert.False((await Call(ownerMcp, "unpublish_route", Id(routeId))).Route!.IsPublic);
        Assert.Equal(AiCommandAction.DeleteRoute, (await Call(ownerMcp, "delete_route", Id(routeId))).Action);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync($"/api/routes/{routeId}")).StatusCode);
    }

    [Fact]
    public async Task CookieIdentity_IsAvailableToMcpTools_WithoutAnyUserIdArgument()
    {
        using var client = factory.CreateClient();
        var email = $"cookie-command-{Guid.NewGuid():N}@trasy.test";
        (await client.PostAsJsonAsync("/api/auth/register", new { email, password = DemoDataSeeder.DemoPassword })).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync("/api/auth/login?useCookies=true", new { email, password = DemoDataSeeder.DemoPassword })).EnsureSuccessStatusCode();
        await using var transport = Transport(client);
        await using var mcp = await McpClient.CreateAsync(transport);
        var result = await Call(mcp, "save_route", new Dictionary<string, object?>()
        { ["name"] = "Cookie command", ["route"] = JsonSerializer.SerializeToElement(Snapshot(), ApiFactory.Json) });
        var me = await client.GetFromJsonAsync<JsonElement>("/api/users/me");
        Assert.Equal(me.GetProperty("id").GetGuid(), result.Route!.OwnerId);
    }

    [Theory]
    [InlineData(0, 3)]
    [InlineData(4, 3)]
    [InlineData(1, 0)]
    [InlineData(1, 21)]
    public async Task SelectionOutsideAvailableContext_IsRejected(int routeNumber, int candidateCount)
    {
        using var client = factory.CreateClient();
        await using var transport = Transport(client);
        await using var mcp = await McpClient.CreateAsync(transport);
        Assert.True((await mcp.CallToolAsync("select_route", new Dictionary<string, object?>()
        { ["routeNumber"] = routeNumber, ["candidateCount"] = candidateCount })).IsError);
    }

    private static HttpClientTransport Transport(HttpClient http) => new(new()
    { Endpoint = new("http://localhost/mcp"), TransportMode = HttpTransportMode.StreamableHttp }, http);
    private static Dictionary<string, object?> Id(Guid id) => new Dictionary<string, object?>() { ["routeId"] = id };
    private static Dictionary<string, object?> SearchArguments() => new Dictionary<string, object?>()
    {
        ["latitude"] = 50.2092, ["longitude"] = 15.8328, ["radiusKm"] = 10,
        ["minLengthKm"] = null, ["maxLengthKm"] = null, ["sort"] = "Newest",
    };
    private static SaveRouteRequest Snapshot() => new("Snapshot", null, ActivityType.Hiking,
        new("LineString", [[15.8328, 50.2092], [15.8338, 50.2102], [15.8328, 50.2092]]), 1000, 800);
    private static async Task<AiCommandResponse> Call(McpClient client, string name, Dictionary<string, object?> arguments)
    {
        var response = await client.CallToolAsync(name, arguments);
        Assert.NotEqual(true, response.IsError);
        var text = Assert.Single(response.Content.OfType<TextContentBlock>());
        return JsonSerializer.Deserialize<AiCommandResponse>(text.Text, ApiFactory.Json)!;
    }
}

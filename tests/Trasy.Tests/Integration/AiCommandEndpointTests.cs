using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Trasy.Api.Modules.Ai;
using Trasy.Api.Infrastructure.Persistence;
using Trasy.Api.Modules.Community;
using Trasy.Api.Shared;

namespace Trasy.Tests.Integration;

[Collection(ApiCollection.Name)]
public class AiCommandEndpointTests(ApiFactory factory)
{
    [Fact]
    public async Task GroqCommand_SelectsRouteThroughMcp()
    {
        var body = JsonSerializer.Serialize(new { choices = new[] { new { finish_reason = "tool_calls", message = new { tool_calls = new[] { new { function = new { name = "select_route", arguments = "{\"routeNumber\":2}" } } } } } } });
        using var app = new CommandApp(factory, body, groq: true);
        using var client = app.Host.CreateClient();
        var result = await Command(client, Context());
        Assert.Equal(AiCommandStatus.Completed, result.Status);
        Assert.Equal(1, result.SelectedIndex);
        Assert.Equal("qwen/qwen3.8-27b", Assert.Single(app.Model.Requests).GetProperty("model").GetString());
    }
    [Fact]
    public async Task AnonymousSelection_UsesActualMcp_AndHidesContextAndCredentialsFromModel()
    {
        using var app = new CommandApp(factory, Tool("select_route", """{"routeNumber":2}"""));
        using var client = app.Host.CreateClient();
        var result = await Command(client, Context());
        Assert.Equal(AiCommandStatus.Completed, result.Status);
        Assert.Equal(1, result.SelectedIndex);
        var tools = app.Model.Requests[0].GetProperty("tools");
        foreach (var tool in tools.EnumerateArray())
        {
            var properties = tool.GetProperty("function").GetProperty("parameters").GetProperty("properties");
            foreach (var forbidden in new[] { "routeId", "userId", "route", "geometry", "latitude", "longitude", "candidateCount" })
                Assert.False(properties.TryGetProperty(forbidden, out _), forbidden);
        }
        Assert.False(app.Model.ReceivedCredentials);
    }

    [Fact]
    public async Task WriteWithoutLogin_DoesNotCreateRoute()
    {
        using var app = new CommandApp(factory, Tool("save_route", """{"name":"No login"}"""));
        using var client = app.Host.CreateClient();
        var result = await Command(client, Context());
        Assert.Equal(AiCommandStatus.RequiresLogin, result.Status);
        Assert.Null(result.Route);
    }

    [Fact]
    public async Task CookieSaveAndRepeatedSave_UseRealCaller_WithoutDuplicateOrSilentRename()
    {
        using var app = new CommandApp(factory, Tool("save_route", """{"name":"Výlet do lesa"}"""));
        using var client = app.Host.CreateClient();
        var owner = await Login(client);
        var result = await Command(client, Context());
        Assert.Equal(owner, result.Route!.OwnerId);
        Assert.Equal("Výlet do lesa", result.Route.Name);
        Assert.False(result.Route.IsPublic);
        var repeated = await Command(client, Context() with { SavedRouteId = result.SavedRouteId });
        Assert.Equal(result.SavedRouteId, repeated.SavedRouteId);
        Assert.Single(await client.GetFromJsonAsync<List<RouteSummaryDto>>("/api/routes/mine", ApiFactory.Json) ?? []);
        Assert.False(app.Model.ReceivedCredentials);
    }

    [Fact]
    public async Task Writes_EnforceVisibilityOwnershipAndRatingRules()
    {
        using var app = new CommandApp(factory, Tool("save_route", "{}"));
        using var owner = app.Host.CreateClient(); using var visitor = app.Host.CreateClient();
        await Login(owner); await Login(visitor);
        var saved = await Command(owner, Context());
        var context = new AiCommandContext(SavedRouteId: saved.SavedRouteId);
        app.Model.Body = Tool("add_favorite", "{}");
        Assert.Equal(HttpStatusCode.NotFound, (await visitor.PostAsJsonAsync("/api/ai/command", new AiCommandRequest("Přidej do oblíbených", context), ApiFactory.Json)).StatusCode);
        app.Model.Body = Tool("publish_route", "{}");
        Assert.True((await Command(owner, context)).Route!.IsPublic);
        app.Model.Body = Tool("rename_route", """{"name":"Stolen"}""");
        Assert.Equal(HttpStatusCode.Forbidden, (await visitor.PostAsJsonAsync("/api/ai/command", new AiCommandRequest("Přejmenuj", context), ApiFactory.Json)).StatusCode);
        app.Model.Body = Tool("add_favorite", "{}");
        Assert.True((await Command(visitor, context)).Route!.IsFavorite);
        app.Model.Body = Tool("rate_route", """{"value":4}""");
        Assert.Equal(4, (await Command(visitor, context)).Route!.MyRating);
        Assert.Equal(AiCommandStatus.NeedsClarification, (await Command(owner, context)).Status);
        app.Model.Body = Tool("remove_rating", "{}");
        Assert.Null((await Command(visitor, context)).Route!.MyRating);
        app.Model.Body = Tool("remove_favorite", "{}");
        Assert.False((await Command(visitor, context)).Route!.IsFavorite);
        app.Model.Body = Tool("rename_route", """{"name":"Renamed"}""");
        Assert.Equal("Renamed", (await Command(owner, context)).Route!.Name);
        app.Model.Body = Tool("unpublish_route", "{}");
        Assert.False((await Command(owner, context)).Route!.IsPublic);
    }

    [Fact]
    public async Task Deletion_RequiresActorBoundUnexpiredConfirmation_AndDoesNotCallModelAgain()
    {
        using var app = new CommandApp(factory, Tool("save_route", "{}"));
        using var owner = app.Host.CreateClient(); using var visitor = app.Host.CreateClient();
        var userId = await Login(owner); await Login(visitor);
        var saved = await Command(owner, Context());
        var routeId = saved.SavedRouteId!.Value;
        app.Model.Body = Tool("delete_route", "{}");
        var pending = await Command(owner, new(SavedRouteId: routeId));
        Assert.Equal(AiCommandStatus.RequiresConfirmation, pending.Status);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync($"/api/routes/{routeId}")).StatusCode);
        var requests = app.Model.Requests.Count;
        var token = new AiCommandConfirmRequest(pending.ConfirmationToken!);
        Assert.Equal(HttpStatusCode.Forbidden, (await visitor.PostAsJsonAsync("/api/ai/command/confirm", token)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync("/api/ai/command/confirm", new AiCommandConfirmRequest("invalid"))).StatusCode);
        var expired = app.Host.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector("Trasy.Ai.Delete.v1")
            .Protect(JsonSerializer.Serialize(new { UserId = userId, RouteId = routeId, ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1) }));
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync("/api/ai/command/confirm", new AiCommandConfirmRequest(expired))).StatusCode);
        var deleted = await owner.PostAsJsonAsync("/api/ai/command/confirm", token).ReadAsync<AiCommandResponse>();
        Assert.Equal(AiCommandAction.DeleteRoute, deleted.Action);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync($"/api/routes/{routeId}")).StatusCode);
        Assert.Equal(requests, app.Model.Requests.Count);
    }

    [Fact]
    public async Task ModelSuccessClaimWithoutTool_IsExplicitlyReportedAsNotExecuted()
    {
        using var app = new CommandApp(factory, """{"message":{"content":"Trasu jsem uložil."}}""");
        using var client = app.Host.CreateClient();
        await Login(client);
        var result = await Command(client, Context());
        Assert.Equal(AiCommandStatus.NeedsClarification, result.Status);
        Assert.StartsWith("Příkaz nebyl proveden.", result.Message);
        Assert.Empty(await client.GetFromJsonAsync<List<RouteSummaryDto>>("/api/routes/mine", ApiFactory.Json) ?? []);
    }

    [Theory]
    [InlineData("select_route", """{"routeNumber":2,"userId":"fake"}""")]
    [InlineData("select_route", """{"routeNumber":2,"routeId":"fake"}""")]
    [InlineData("select_route", """{"routeNumber":2,"geometry":{}}""")]
    [InlineData("select_route", """{"routeNumber":1,"routeNumber":2}""")]
    [InlineData("select_route", """{"routeNumber":"2"}""")]
    [InlineData("generate_routes", "{}")]
    public async Task InjectedContextAndUnsupportedTools_AreRejected(string tool, string args)
    {
        using var app = new CommandApp(factory, Tool(tool, args)); using var client = app.Host.CreateClient();
        Assert.Equal(HttpStatusCode.BadGateway, (await client.PostAsJsonAsync("/api/ai/command", new AiCommandRequest("Příkaz", Context()), ApiFactory.Json)).StatusCode);
    }

    [Fact]
    public async Task SearchAndClarification_UseOnlyCurrentStart_AndValidateSelectionBounds()
    {
        using var app = new CommandApp(factory, Tool("search_routes", """{"radiusKm":10,"sort":"Newest"}""")); using var client = app.Host.CreateClient();
        var found = await Command(client, Context());
        Assert.Equal(AiCommandAction.SearchRoutes, found.Action);
        Assert.NotNull(found.Routes); Assert.All(found.Routes, r => Assert.True(r.IsPublic));
        app.Model.Body = Tool("select_route", """{"routeNumber":4}""");
        Assert.Equal(AiCommandStatus.NeedsClarification, (await Command(client, Context())).Status);
        app.Model.Body = """{"message":{"content":"Kterou trasu chcete?"}}""";
        Assert.Equal(AiCommandStatus.NeedsClarification, (await Command(client, Context())).Status);
        var count = app.Model.Requests.Count;
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/ai/command", new AiCommandRequest("Příkaz", new(CandidateCount: 21)), ApiFactory.Json)).StatusCode);
        Assert.Equal(count, app.Model.Requests.Count);
    }

    private static AiCommandContext Context() => new(3, 0,
        new("Current loop", null, ActivityType.Hiking, new("LineString", [[15.8328,50.2092],[15.8338,50.2102],[15.8328,50.2092]]), 1000, 800),
        Start: new(50.2092, 15.8328));
    private static Task<AiCommandResponse> Command(HttpClient client, AiCommandContext context) =>
        client.PostAsJsonAsync("/api/ai/command", new AiCommandRequest("Proveď tento příkaz", context), ApiFactory.Json).ReadAsync<AiCommandResponse>();
    private static async Task<Guid> Login(HttpClient client)
    {
        var email = $"command-{Guid.NewGuid():N}@trasy.test";
        (await client.PostAsJsonAsync("/api/auth/register", new { email, password = DemoDataSeeder.DemoPassword })).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync("/api/auth/login?useCookies=true", new { email, password = DemoDataSeeder.DemoPassword })).EnsureSuccessStatusCode();
        return (await client.GetFromJsonAsync<JsonElement>("/api/users/me")).GetProperty("id").GetGuid();
    }
    private static string Tool(string name, string args) => JsonSerializer.Serialize(new { message = new { tool_calls = new[] { new { function = new { name, arguments = JsonDocument.Parse(args).RootElement.Clone() } } } } });
    private sealed class CommandApp : IDisposable
    {
        public WebApplicationFactory<Program> Host { get; }
        public FakeModel Model { get; }
        public CommandApp(ApiFactory source, string response, bool groq = false)
        {
            Model = new(response);
            Host = source.WithWebHostBuilder(builder =>
            {
                builder.UseSetting("Ai:McpEndpoint", "http://localhost/mcp");
                if (groq)
                {
                    builder.UseSetting("Ai:Provider", "Groq");
                    builder.UseSetting("Ai:Groq:ApiKey", "test-key");
                }
                builder.ConfigureTestServices(services =>
                {
                    services.AddHttpClient("Ollama").ConfigurePrimaryHttpMessageHandler(() => Model);
                    if (groq) services.AddHttpClient("Groq").ConfigurePrimaryHttpMessageHandler(() => Model);
                    services.AddHttpClient("AiMcp").ConfigurePrimaryHttpMessageHandler(() => Host!.Server.CreateHandler());
                });
            });
        }
        public void Dispose() => Host.Dispose();
    }
    private sealed class FakeModel(string body) : HttpMessageHandler
    {
        public string Body { get; set; } = body;
        public List<JsonElement> Requests { get; } = [];
        public bool ReceivedCredentials;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            ReceivedCredentials |= request.Headers.Contains("Cookie") || request.Headers.Contains("Authorization");
            Requests.Add(JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct)).RootElement.Clone());
            return new(HttpStatusCode.OK) { Content = new StringContent(Body, System.Text.Encoding.UTF8, "application/json") };
        }
    }
}

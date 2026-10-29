using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using DotNet.Testcontainers.Images;
using Testcontainers.PostgreSql;
using Trasy.Api.Infrastructure.Persistence;

namespace Trasy.Tests.Integration;

/// <summary>
/// Runs the real API against a throwaway PostGIS container (requires a running Docker daemon).
/// Migrations and demo seed data are applied on startup, exactly like in development.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    // amd64-only image (same as compose.yaml); Apple Silicon runs it via emulation.
    private readonly PostgreSqlContainer _db =
        new PostgreSqlBuilder(new DockerImage("postgis/postgis:17-3.5", new Platform("linux/amd64"))).Build();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", _db.GetConnectionString());
        builder.UseSetting("Database:ApplyMigrationsOnStartup", "true");
        builder.UseSetting("Database:SeedDemoData", "true");
        builder.UseSetting("Swagger:Enabled", "true");
        builder.UseSetting("Cors:AllowAnyLocalhost", "true");
        builder.UseSetting("Cors:AllowedOrigins:0", AllowedTestOrigin);
    }

    public const string AllowedTestOrigin = "https://trasy.example";

    public async Task<HttpClient> CreateAuthenticatedClientAsync(string email, string password = DemoDataSeeder.DemoPassword)
    {
        var client = CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        response.EnsureSuccessStatusCode();
        var token = await response.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", token.GetProperty("accessToken").GetString());
        return client;
    }

    public async Task<HttpClient> RegisterAndLoginAsync()
    {
        var email = $"user-{Guid.NewGuid():N}@trasy.test";
        var response = await CreateClient().PostAsJsonAsync("/api/auth/register", new { email, password = DemoDataSeeder.DemoPassword });
        response.EnsureSuccessStatusCode();
        return await CreateAuthenticatedClientAsync(email);
    }

    public Task InitializeAsync() => _db.StartAsync();

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await _db.DisposeAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>
{
    public const string Name = "api";
}

public static class HttpExtensions
{
    public static async Task<T> ReadAsync<T>(this HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"{(int)response.StatusCode} {response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        }
        return (await response.Content.ReadFromJsonAsync<T>(ApiFactory.Json))!;
    }

    public static async Task<T> ReadAsync<T>(this Task<HttpResponseMessage> response) =>
        await (await response).ReadAsync<T>();
}

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Trasy.Api.Infrastructure.Persistence;
using Trasy.Api.Modules.Identity;

namespace Trasy.Tests.Integration;

/// <summary>What a browser frontend relies on: cookie login, CORS with credentials, a stable OpenAPI contract.</summary>
[Collection(ApiCollection.Name)]
public class FrontendBrowserIntegrationTests(ApiFactory factory)
{
    private const string FrontendOrigin = "http://localhost:5200";

    [Fact]
    public async Task CookieLogin_AuthenticatesFollowingRequests_AndLogoutEndsSession()
    {
        var browser = factory.CreateClient(); // keeps cookies like a browser

        var login = await browser.PostAsJsonAsync("/api/auth/login?useCookies=true",
            new { email = DemoDataSeeder.DemoUserEmail, password = DemoDataSeeder.DemoPassword });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var cookie = Assert.Single(login.Headers.GetValues("Set-Cookie"), c => c.StartsWith("trasy.auth="));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", cookie, StringComparison.OrdinalIgnoreCase);

        var me = await browser.GetAsync("/api/users/me").ReadAsync<CurrentUserDto>();
        Assert.Equal(DemoDataSeeder.DemoUserEmail, me.Email);

        Assert.Equal(HttpStatusCode.NoContent, (await browser.PostAsJsonAsync("/api/auth/logout", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync("/api/users/me")).StatusCode);
    }

    [Fact]
    public async Task UserFacingErrors_AreCzech()
    {
        var client = factory.CreateClient();

        // Registration errors come from ASP.NET Core Identity and are shown in the UI as-is.
        var weak = await client.PostAsJsonAsync("/api/auth/register", new { email = $"weak-{Guid.NewGuid():N}@trasy.test", password = "abc" });
        var weakProblem = await weak.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
        Assert.Equal("Zadání obsahuje chyby.", weakProblem.GetProperty("title").GetString());
        var messages = weakProblem.GetProperty("errors").EnumerateObject().SelectMany(e => e.Value.EnumerateArray()).Select(m => m.GetString()).ToList();
        Assert.Contains("Heslo musí mít alespoň 6 znaků.", messages);
        Assert.Contains("Heslo musí obsahovat alespoň jednu číslici (0–9).", messages);

        var duplicate = await client.PostAsJsonAsync("/api/auth/register", new { email = DemoDataSeeder.DemoUserEmail, password = DemoDataSeeder.DemoPassword });
        Assert.Contains($"Účet s e-mailem {DemoDataSeeder.DemoUserEmail} už existuje.", await duplicate.Content.ReadAsStringAsync());

        // Framework-generated problems (status-code pages) get Czech titles too.
        var anonymous = await client.GetAsync("/api/users/me");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal("Nejste přihlášeni.", (await anonymous.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString());

        // Our own validation messages.
        var invalidSearch = await client.GetAsync("/api/routes/public?lat=999&lon=0");
        Assert.Contains("Neplatné souřadnice.", await invalidSearch.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData(FrontendOrigin, true)]
    [InlineData(ApiFactory.AllowedTestOrigin, true)]
    [InlineData("https://evil.example", false)]
    public async Task CorsPreflight_AllowsConfiguredAndLocalhostOrigins_WithCredentials(string origin, bool allowed)
    {
        using var request = new HttpRequestMessage(HttpMethod.Options, "/api/routes");
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", "POST");
        request.Headers.Add("Access-Control-Request-Headers", "content-type");

        var response = await factory.CreateClient().SendAsync(request);

        if (allowed)
        {
            Assert.Equal(origin, Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
            Assert.Equal("true", Assert.Single(response.Headers.GetValues("Access-Control-Allow-Credentials")));
        }
        else
        {
            Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
        }
    }

    [Fact]
    public async Task ErrorResponses_StillCarryCorsHeaders()
    {
        // Otherwise the browser hides a 400 behind a generic CORS error.
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/routes/public?lat=999&lon=0");
        request.Headers.Add("Origin", FrontendOrigin);

        var response = await factory.CreateClient().SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(FrontendOrigin, Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
    }

}

// OpenAPI generation does not access the database; keeping it independent makes
// contract regeneration possible without starting the PostGIS test container.
public class FrontendIntegrationTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    /// <summary>
    /// docs/openapi.json is the contract frontend developers (and their coding agents) read.
    /// After changing the API, regenerate it:  UPDATE_OPENAPI=1 dotnet test --filter OpenApiDocument
    /// </summary>
    [Fact]
    public async Task OpenApiDocument_IsUpToDate()
    {
        using var app = factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("Database:ApplyMigrationsOnStartup", "false");
            builder.UseSetting("Database:SeedDemoData", "false");
            builder.UseSetting("Swagger:Enabled", "true");
        });
        var actual = Normalize(await app.CreateClient().GetStringAsync("/swagger/v1/swagger.json"));
        using var document = JsonDocument.Parse(actual);
        var parameters = document.RootElement.GetProperty("paths").GetProperty("/api/routes/public")
            .GetProperty("get").GetProperty("parameters").EnumerateArray().ToArray();
        var radius = Assert.Single(parameters, p => p.GetProperty("name").GetString() == "RadiusKm");
        var take = Assert.Single(parameters, p => p.GetProperty("name").GetString() == "Take");
        Assert.Equal(10, radius.GetProperty("schema").GetProperty("default").GetDouble());
        Assert.Equal(20, take.GetProperty("schema").GetProperty("default").GetInt32());
        var path = Path.Combine(FindRepositoryRoot(), "docs", "openapi.json");

        if (Environment.GetEnvironmentVariable("UPDATE_OPENAPI") == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllTextAsync(path, actual);
            return;
        }

        var expected = File.Exists(path) ? Normalize(await File.ReadAllTextAsync(path)) : null;
        var diagnosticPath = Environment.GetEnvironmentVariable("OPENAPI_FAILURE_OUTPUT");
        if (expected != actual && !string.IsNullOrWhiteSpace(diagnosticPath))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(diagnosticPath))!);
            await File.WriteAllTextAsync(diagnosticPath, actual);
        }
        Assert.NotNull(expected);
        // xUnit displays the first differing characters, which makes platform-specific
        // serialization differences diagnosable from CI logs.
        Assert.Equal(expected, actual);
    }

    private static string Normalize(string json) => json.Replace("\r\n", "\n").Trim() + "\n";

    private static string FindRepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Trasy.sln"))) return dir.FullName;
        }
        throw new InvalidOperationException("Repository root (Trasy.sln) not found.");
    }
}

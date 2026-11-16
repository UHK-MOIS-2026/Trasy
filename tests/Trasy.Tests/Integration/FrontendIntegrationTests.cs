using System.Net;
using System.Net.Http.Json;
using Trasy.Api.Infrastructure.Persistence;
using Trasy.Api.Modules.Identity;

namespace Trasy.Tests.Integration;

/// <summary>What a browser frontend relies on: cookie login, CORS with credentials, a stable OpenAPI contract.</summary>
[Collection(ApiCollection.Name)]
public class FrontendIntegrationTests(ApiFactory factory)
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

    /// <summary>
    /// docs/openapi.json is the contract frontend developers (and their coding agents) read.
    /// After changing the API, regenerate it:  UPDATE_OPENAPI=1 dotnet test --filter OpenApiDocument
    /// </summary>
    [Fact]
    public async Task OpenApiDocument_IsUpToDate()
    {
        var actual = Normalize(await factory.CreateClient().GetStringAsync("/swagger/v1/swagger.json"));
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

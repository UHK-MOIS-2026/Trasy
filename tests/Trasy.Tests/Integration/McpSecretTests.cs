using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Trasy.Api.Modules.Ai;

namespace Trasy.Tests.Integration;

public sealed class McpSecretTests
{
    // Public test fixture value; production requires a newly generated secret.
    private const string TestSecret = "abcdefghijklmnopqrstuvwxyz0123456789ABCDEFG";

    private static WebApplicationFactory<Program> CreateFactory(string? secret) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("Database:ApplyMigrationsOnStartup", "false");
            builder.UseSetting("Database:SeedDemoData", "false");
            builder.UseSetting("Security:RequireMcpSecret", "true");
            builder.UseSetting("Security:McpSecret", secret);
        });

    [Theory]
    [InlineData(null)]
    [InlineData("wrong")]
    [InlineData("abcdefghijklmnopqrstuvwxyz0123456789ABCDEFH")]
    public async Task Mcp_RejectsMissingOrIncorrectSecret(string? supplied)
    {
        await using var factory = CreateFactory(TestSecret);
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/mcp");
        if (supplied is not null) request.Headers.Add(McpSecurity.HeaderName, supplied);
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Mcp_AcceptsValidSecret()
    {
        await using var factory = CreateFactory(TestSecret);
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/mcp");
        request.Headers.Add(McpSecurity.HeaderName, TestSecret);
        using var response = await client.SendAsync(request);
        Assert.NotEqual(HttpStatusCode.NotFound, response.StatusCode);
        Assert.True((int)response.StatusCode < 500);
    }

    [Fact]
    public void InternalMcpClient_SendsConfiguredSecret()
    {
        using var factory = CreateFactory(TestSecret);
        using var hostClient = factory.CreateClient();
        using var client = factory.Services.GetRequiredService<IHttpClientFactory>().CreateClient("AiMcp");
        Assert.Equal(TestSecret, Assert.Single(client.DefaultRequestHeaders.GetValues(McpSecurity.HeaderName)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("short")]
    [InlineData("abcdefghijklmnopqrstuvwxyz0123456789ABCDEF!")]
    public void MissingOrInvalidConfiguredSecret_PreventsStartup(string? secret)
    {
        using var factory = CreateFactory(secret);
        var exception = Assert.ThrowsAny<Exception>(() => factory.CreateClient());
        Assert.Contains("Security:McpSecret", exception.ToString());
    }
}

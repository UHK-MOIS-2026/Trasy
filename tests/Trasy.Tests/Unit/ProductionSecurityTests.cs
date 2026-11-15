using System.Net;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Trasy.Api.Shared;

namespace Trasy.Tests.Unit;

public class ProductionSecurityTests
{
    [Theory]
    [InlineData("Production", true, 10, CookieSecurePolicy.Always)]
    [InlineData("Production", false, 10, CookieSecurePolicy.SameAsRequest)]
    [InlineData("Development", true, 6, CookieSecurePolicy.SameAsRequest)]
    [InlineData("Testing", false, 6, CookieSecurePolicy.SameAsRequest)]
    public void ProductionPolicy_StrengthensPasswordsAndConfiguredCookie_WithoutChangingDevDefaults(
        string environment, bool https, int passwordLength, CookieSecurePolicy cookiePolicy)
    {
        var services = new ServiceCollection();
        services.AddProductionSecurity(Configuration(new() { ["Security:RequireHttps"] = https.ToString() }), new Environment(environment));
        using var provider = services.BuildServiceProvider();
        // Development intentionally does not register any security overrides.
        var identity = provider.GetService<IOptions<IdentityOptions>>()?.Value ?? new IdentityOptions();
        var cookie = provider.GetService<IOptionsMonitor<CookieAuthenticationOptions>>()?.Get(IdentityConstants.ApplicationScheme) ?? new CookieAuthenticationOptions();
        Assert.Equal(passwordLength, identity.Password.RequiredLength);
        Assert.Equal(cookiePolicy, cookie.Cookie.SecurePolicy);
        Assert.True(cookie.Cookie.HttpOnly);
        Assert.Equal(SameSiteMode.Lax, cookie.Cookie.SameSite);
    }

    [Fact]
    public void SharedBudgets_AreIndependentAcrossAuthAndExpensiveRoutes_AndIgnoreProxyIp()
    {
        using var limiter = ProductionSecurity.CreateLimiter(Configuration());
        for (var i = 0; i < 120; i++)
        {
            using var lease = limiter.AttemptAcquire(Request("/api/auth/login", ip: $"10.0.0.{i % 100 + 1}"));
            Assert.True(lease.IsAcquired);
        }
        using var rejectedAuth = limiter.AttemptAcquire(Request("/api/auth/register"));
        Assert.False(rejectedAuth.IsAcquired);
        Assert.True(rejectedAuth.TryGetMetadata(MetadataName.RetryAfter, out var retry));
        Assert.True(retry > TimeSpan.Zero);
        for (var i = 0; i < 30; i++)
        {
            using var lease = limiter.AttemptAcquire(Request(i % 2 == 0 ? "/api/ai/command" : "/api/planning/recalculate"));
            Assert.True(lease.IsAcquired);
        }
        using var rejectedAi = limiter.AttemptAcquire(Request("/api/ai/plan"));
        Assert.False(rejectedAi.IsAcquired);
        foreach (var context in new[] { Request("/mcp"), Request("/health", "GET"), Request("/api/routes/public", "GET") })
        {
            using var lease = limiter.AttemptAcquire(context);
            Assert.True(lease.IsAcquired);
        }
    }

    [Fact]
    public void ConfiguredBudget_IsEnforced_AndInvalidConfigurationIsRejected()
    {
        using var limiter = ProductionSecurity.CreateLimiter(Configuration(new() { ["Security:AuthRequestsPerMinute"] = "1" }));
        using var first = limiter.AttemptAcquire(Request("/api/auth/login"));
        using var second = limiter.AttemptAcquire(Request("/api/auth/login"));
        Assert.True(first.IsAcquired); Assert.False(second.IsAcquired);
        Assert.Throws<InvalidOperationException>(() => ProductionSecurity.CreateLimiter(Configuration(new() { ["Security:AuthRequestsPerMinute"] = "0" })));
    }

    private static IConfiguration Configuration(Dictionary<string, string?>? values = null) =>
        new ConfigurationBuilder().AddInMemoryCollection(values ?? new()).Build();
    private static HttpContext Request(string path, string method = "POST", string ip = "10.0.0.1")
    {
        var context = new DefaultHttpContext(); context.Request.Path = path; context.Request.Method = method;
        context.Connection.RemoteIpAddress = IPAddress.Parse(ip); return context;
    }
    private sealed class Environment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "Trasy.Tests";
        public string ContentRootPath { get; set; } = ".";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}

using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;

namespace Trasy.Api.Shared;

/// <summary>Deployment defaults; budgets are shared by all callers of one API instance, not partitioned by proxy IP.</summary>
public static class ProductionSecurity
{
    public static IServiceCollection AddProductionSecurity(this IServiceCollection services,
        IConfiguration configuration, IHostEnvironment environment)
    {
        if (!environment.IsProduction()) return services;
        services.PostConfigure<IdentityOptions>(options => options.Password.RequiredLength = Math.Max(10, options.Password.RequiredLength));
        services.PostConfigure<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme, options =>
        {
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Lax;
            if (configuration.GetValue<bool>("Security:RequireHttps"))
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        });
        services.AddRateLimiter(options =>
        {
            options.GlobalLimiter = CreateLimiter(configuration);
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, ct) =>
            {
                var retry = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var delay) ? delay.TotalSeconds : 60;
                context.HttpContext.Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(retry)).ToString(CultureInfo.InvariantCulture);
                await Results.Problem(statusCode: StatusCodes.Status429TooManyRequests,
                    title: "Too many requests", detail: "The application request budget was exhausted. Please try again later.")
                    .ExecuteAsync(context.HttpContext);
            };
        });
        return services;
    }

    public static PartitionedRateLimiter<HttpContext> CreateLimiter(IConfiguration configuration)
    {
        var authLimit = ReadLimit(configuration, "Security:AuthRequestsPerMinute", 120);
        var expensiveLimit = ReadLimit(configuration, "Security:ExpensiveRequestsPerMinute", 30);
        return PartitionedRateLimiter.Create<HttpContext, string>(context =>
        {
            if (context.Request.Path.StartsWithSegments("/api/auth"))
                return Window("auth", authLimit);
            if (HttpMethods.IsPost(context.Request.Method) &&
                (context.Request.Path.StartsWithSegments("/api/ai") || context.Request.Path.StartsWithSegments("/api/planning")))
                return Window("expensive", expensiveLimit);
            return RateLimitPartition.GetNoLimiter("unrestricted");
        });
    }

    private static RateLimitPartition<string> Window(string key, int limit) =>
        RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = limit, Window = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true,
        });

    private static int ReadLimit(IConfiguration configuration, string key, int defaultValue)
    {
        var value = configuration.GetValue<int?>(key) ?? defaultValue;
        return value is >= 1 and <= 10000 ? value : throw new InvalidOperationException($"{key} must be between 1 and 10000.");
    }
}

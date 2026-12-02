using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;
using Trasy.Api.Infrastructure.Persistence;
using Trasy.Api.Shared;

namespace Trasy.Api.Modules.Identity;

// Identity's endpoint metadata differs between ASP.NET Core patch versions.
// Document the validation response consistently without changing the endpoint's behavior.
public sealed class IdentityConfirmationResponseFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        if (!string.Equals(context.ApiDescription.RelativePath, "api/auth/resendConfirmationEmail", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(context.ApiDescription.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase)) return;

        operation.Responses["400"] = new OpenApiResponse
        {
            Description = "Bad Request",
            Content = new Dictionary<string, OpenApiMediaType>
            {
                ["application/problem+json"] = new()
                {
                    Schema = context.SchemaGenerator.GenerateSchema(typeof(HttpValidationProblemDetails), context.SchemaRepository)
                }
            }
        };
    }
}

public record CurrentUserDto(Guid Id, string Email, string? DisplayName, DateTime CreatedAt);

public record UpdateProfileRequest(string DisplayName);

public static class IdentityModule
{
    public static IServiceCollection AddIdentityModule(this IServiceCollection services)
    {
        services.AddAuthorization();
        // ASP.NET Core Identity with its built-in bearer tokens (see README ADR-009).
        services.AddIdentityApiEndpoints<AppUser>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddErrorDescriber<CzechIdentityErrorDescriber>();

        // Browser clients log in with ?useCookies=true (ADR-018). HttpOnly + SameSite=Lax are the Identity defaults.
        services.ConfigureApplicationCookie(o =>
        {
            o.Cookie.Name = "trasy.auth";
            // An API must answer 401/403, not redirect to a login page.
            o.Events.OnRedirectToLogin = context =>
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            };
            o.Events.OnRedirectToAccessDenied = context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            };
        });
        return services;
    }

    public static IEndpointRouteBuilder MapIdentityEndpoints(this IEndpointRouteBuilder app)
    {
        // POST /api/auth/register, /api/auth/login (returns accessToken + refreshToken), /api/auth/refresh, ...
        var auth = app.MapGroup("/api/auth").WithTags("Auth");
        auth.MapIdentityApi<AppUser>();

        // Identity API has no logout. Requiring a JSON body ({}) forces a CORS preflight, so other sites can't trigger it.
        auth.MapPost("/logout", async (SignInManager<AppUser> signInManager, [FromBody] object empty) =>
            {
                await signInManager.SignOutAsync();
                return TypedResults.NoContent();
            })
            .RequireAuthorization()
            .WithSummary("Log out (clears the auth cookie). Send an empty JSON object {} as body.");

        var users = app.MapGroup("/api/users").WithTags("Users").RequireAuthorization();

        users.MapGet("/me", async (ClaimsPrincipal principal, UserManager<AppUser> userManager) =>
        {
            var user = await userManager.FindByIdAsync(principal.GetUserId().ToString())
                       ?? throw new NotFoundException("Uživatel nebyl nalezen.");
            return ToDto(user);
        });

        users.MapPut("/me", async (UpdateProfileRequest request, ClaimsPrincipal principal, UserManager<AppUser> userManager) =>
        {
            var displayName = request.DisplayName?.Trim();
            if (string.IsNullOrEmpty(displayName) || displayName.Length > AppUser.DisplayNameMaxLength)
                ValidationErrors.Throw("displayName", $"Zobrazované jméno musí mít 1–{AppUser.DisplayNameMaxLength} znaků.");

            var user = await userManager.FindByIdAsync(principal.GetUserId().ToString())
                       ?? throw new NotFoundException("Uživatel nebyl nalezen.");
            user.DisplayName = displayName;
            await userManager.UpdateAsync(user);
            return ToDto(user);
        });

        return app;
    }

    private static CurrentUserDto ToDto(AppUser user) =>
        new(user.Id, user.Email ?? "", user.DisplayName, user.CreatedAt);
}

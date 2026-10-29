using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Trasy.Api.Infrastructure.Persistence;
using Trasy.Api.Shared;

namespace Trasy.Api.Modules.Identity;

public record CurrentUserDto(Guid Id, string Email, string? DisplayName, DateTime CreatedAt);

public record UpdateProfileRequest(string DisplayName);

public static class IdentityModule
{
    public static IServiceCollection AddIdentityModule(this IServiceCollection services)
    {
        services.AddAuthorization();
        // ASP.NET Core Identity with its built-in bearer tokens (see README ADR-009).
        services.AddIdentityApiEndpoints<AppUser>()
            .AddEntityFrameworkStores<AppDbContext>();
        return services;
    }

    public static IEndpointRouteBuilder MapIdentityEndpoints(this IEndpointRouteBuilder app)
    {
        // POST /api/auth/register, /api/auth/login (returns accessToken + refreshToken), /api/auth/refresh, ...
        app.MapGroup("/api/auth").WithTags("Auth").MapIdentityApi<AppUser>();

        var users = app.MapGroup("/api/users").WithTags("Users").RequireAuthorization();

        users.MapGet("/me", async (ClaimsPrincipal principal, UserManager<AppUser> userManager) =>
        {
            var user = await userManager.FindByIdAsync(principal.GetUserId().ToString())
                       ?? throw new NotFoundException("User not found.");
            return ToDto(user);
        });

        users.MapPut("/me", async (UpdateProfileRequest request, ClaimsPrincipal principal, UserManager<AppUser> userManager) =>
        {
            var displayName = request.DisplayName?.Trim();
            if (string.IsNullOrEmpty(displayName) || displayName.Length > AppUser.DisplayNameMaxLength)
                ValidationErrors.Throw("displayName", $"Display name must have 1–{AppUser.DisplayNameMaxLength} characters.");

            var user = await userManager.FindByIdAsync(principal.GetUserId().ToString())
                       ?? throw new NotFoundException("User not found.");
            user.DisplayName = displayName;
            await userManager.UpdateAsync(user);
            return ToDto(user);
        });

        return app;
    }

    private static CurrentUserDto ToDto(AppUser user) =>
        new(user.Id, user.Email ?? "", user.DisplayName, user.CreatedAt);
}

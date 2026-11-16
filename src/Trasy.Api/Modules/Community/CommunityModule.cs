using System.Security.Claims;
using Microsoft.OpenApi.Any;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;
using Trasy.Api.Shared;

namespace Trasy.Api.Modules.Community;

// ASP.NET Core 10 omits constructor defaults from AsParameters metadata.
// Preserve the defaults in the public contract using the request type's values.
public sealed class PublicRouteQueryDefaultsFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        if (!string.Equals(context.ApiDescription.RelativePath, "api/routes/public", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(context.ApiDescription.HttpMethod, "GET", StringComparison.OrdinalIgnoreCase)) return;

        var constructor = typeof(PublicRouteQuery).GetConstructors().Single();
        foreach (var parameter in operation.Parameters)
        {
            var source = constructor.GetParameters().FirstOrDefault(p =>
                string.Equals(p.Name, parameter.Name, StringComparison.OrdinalIgnoreCase));
            if (source?.DefaultValue is double number) parameter.Schema.Default = new OpenApiDouble(number);
            else if (source?.DefaultValue is int count) parameter.Schema.Default = new OpenApiInteger(count);
        }
    }
}

public static class CommunityModule
{
    public static IServiceCollection AddCommunityModule(this IServiceCollection services) => services
        .AddScoped<RouteService>()
        .AddScoped<CommunityService>();

    public static IEndpointRouteBuilder MapCommunityEndpoints(this IEndpointRouteBuilder app)
    {
        var routes = app.MapGroup("/api/routes").WithTags("Routes");

        routes.MapPost("/", async (SaveRouteRequest request, ClaimsPrincipal user, RouteService service, CancellationToken ct) =>
            {
                var route = await service.SaveAsync(user.GetUserId(), request, ct);
                return TypedResults.Created($"/api/routes/{route.Id}", route);
            })
            .RequireAuthorization()
            .WithSummary("Save a route (e.g. a generated candidate) to the current user's account");

        routes.MapGet("/mine", (ClaimsPrincipal user, RouteService service, CancellationToken ct) =>
                service.GetOwnedAsync(user.GetUserId(), ct))
            .RequireAuthorization()
            .WithSummary("Routes owned by the current user (public and private)");

        routes.MapGet("/public", ([AsParameters] PublicRouteQuery query, RouteService service, CancellationToken ct) =>
                service.SearchPublicAsync(query, ct))
            .WithSummary("Community search: public routes starting within radiusKm of a point");

        routes.MapGet("/{id:guid}", (Guid id, ClaimsPrincipal user, RouteService service, CancellationToken ct) =>
                service.GetAsync(id, user.FindUserId(), ct))
            .WithSummary("Route detail incl. GeoJSON geometry and nearby POIs (public, or own private route)");

        routes.MapPatch("/{id:guid}", (Guid id, UpdateRouteRequest request, ClaimsPrincipal user, RouteService service, CancellationToken ct) =>
                service.UpdateAsync(id, user.GetUserId(), request, ct))
            .RequireAuthorization()
            .WithSummary("Rename / publish / unpublish own route");

        routes.MapDelete("/{id:guid}", async (Guid id, ClaimsPrincipal user, RouteService service, CancellationToken ct) =>
            {
                await service.DeleteAsync(id, user.GetUserId(), ct);
                return TypedResults.NoContent();
            })
            .RequireAuthorization();

        routes.MapPut("/{id:guid}/rating", async (Guid id, RateRouteRequest request, ClaimsPrincipal user, CommunityService service, CancellationToken ct) =>
            {
                await service.RateAsync(user.GetUserId(), id, request.Value, ct);
                return TypedResults.NoContent();
            })
            .RequireAuthorization()
            .WithSummary("Rate a public route 1–5 (creates or updates the current user's rating)");

        routes.MapDelete("/{id:guid}/rating", async (Guid id, ClaimsPrincipal user, CommunityService service, CancellationToken ct) =>
            {
                await service.RemoveRatingAsync(user.GetUserId(), id, ct);
                return TypedResults.NoContent();
            })
            .RequireAuthorization();

        routes.MapPut("/{id:guid}/favorite", async (Guid id, ClaimsPrincipal user, CommunityService service, CancellationToken ct) =>
            {
                await service.AddFavoriteAsync(user.GetUserId(), id, ct);
                return TypedResults.NoContent();
            })
            .RequireAuthorization()
            .WithSummary("Add route to favorites (idempotent)");

        routes.MapDelete("/{id:guid}/favorite", async (Guid id, ClaimsPrincipal user, CommunityService service, CancellationToken ct) =>
            {
                await service.RemoveFavoriteAsync(user.GetUserId(), id, ct);
                return TypedResults.NoContent();
            })
            .RequireAuthorization();

        app.MapGet("/api/favorites", (ClaimsPrincipal user, CommunityService service, CancellationToken ct) =>
                service.GetFavoritesAsync(user.GetUserId(), ct))
            .RequireAuthorization()
            .WithTags("Routes")
            .WithSummary("Current user's favorite routes");

        return app;
    }
}

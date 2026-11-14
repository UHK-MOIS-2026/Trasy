using Trasy.Api.Modules.Community;
using Trasy.Api.Modules.Places;
using Trasy.Api.Shared;

namespace Trasy.Api.Modules.RoutePlanning;

public record GenerateRoutesRequest(
    GeoPoint Start,
    ActivityType ActivityType,
    double DistanceKm,
    string[]? Preferences = null,
    int Alternatives = 3);

public record RouteCandidateDto(
    int Rank,
    string Name,
    ActivityType ActivityType,
    double DistanceMeters,
    double DurationSeconds,
    double? ElevationGainMeters,
    int Score,
    GeoJsonLineString Geometry,
    IReadOnlyList<RoutePoiDto> Pois,
    int PoiCount);

/// <summary>Orchestrates route generation: routing engine → POIs along each candidate → ranking.</summary>
public sealed class RoutePlanningService(IRouteGenerator generator, IPoiProvider poiProvider)
{
    public const double MinDistanceKm = 1;
    public const double MaxDistanceKm = 200;
    public const int MaxAlternatives = 5;

    public async Task<IReadOnlyList<RouteCandidateDto>> GenerateAsync(GenerateRoutesRequest request, CancellationToken ct)
    {
        var errors = new ValidationErrors();
        if (request.ActivityType != ActivityType.Hiking)
            errors.Add("activityType", "Only Hiking is supported.");
        if (request.Start is null || !Geo.IsValidLatLon(request.Start.Lat, request.Start.Lon))
            errors.Add("start", "Valid start coordinates are required.");
        if (request.DistanceKm is < MinDistanceKm or > MaxDistanceKm)
            errors.Add("distanceKm", $"Must be between {MinDistanceKm} and {MaxDistanceKm} km.");
        if (request.Alternatives is < 1 or > MaxAlternatives)
            errors.Add("alternatives", $"Must be between 1 and {MaxAlternatives}.");
        var preferences = (request.Preferences ?? []).Select(p => p.Trim().ToLowerInvariant()).Distinct().ToList();
        foreach (var unknown in preferences.Where(p => !PoiCategory.All.Contains(p)))
            errors.Add("preferences", $"Unknown preference '{unknown}'. Allowed: {string.Join(", ", PoiCategory.All)}.");
        errors.ThrowIfAny();

        var targetMeters = request.DistanceKm * 1000;
        var generated = await generator.GenerateLoopsAsync(
            new RouteGenerationRequest(
                Geo.Point(request.Start!.Lat, request.Start.Lon), request.ActivityType, targetMeters, request.Alternatives),
            ct);

        var scored = new List<(GeneratedRoute Route, IReadOnlyList<NearbyPoi> Pois, int Score)>();
        foreach (var route in generated)
        {
            var pois = await poiProvider.FindNearRouteAsync(route.Geometry, RouteService.PoiSearchRadiusMeters, ct);
            var score = RouteRanker.Score(targetMeters, route.DistanceMeters, pois.Select(p => p.Poi.Category), preferences);
            scored.Add((route, pois, score));
        }

        return scored
            .OrderByDescending(s => s.Score)
            .Select((s, index) => new RouteCandidateDto(
                index + 1,
                $"Route {(char)('A' + index)}",
                request.ActivityType,
                Math.Round(s.Route.DistanceMeters),
                Math.Round(s.Route.DurationSeconds),
                s.Route.ElevationGainMeters,
                s.Score,
                GeoJsonLineString.From(s.Route.Geometry),
                s.Pois.Take(RouteService.MaxPoisInResponse).Select(p => new RoutePoiDto(
                    p.Poi.Id, p.Poi.Name, p.Poi.Category, GeoPoint.From(p.Poi.Location), Math.Round(p.DistanceMeters)))
                    .ToList(),
                s.Pois.Count))
            .ToList();
    }
}

public static class RoutePlanningModule
{
    /// <summary>
    /// Uses openrouteservice when Routing:OpenRouteService:ApiKey is configured, otherwise the offline synthetic generator.
    /// </summary>
    public static IServiceCollection AddRoutePlanningModule(this IServiceCollection services, IConfiguration configuration)
    {
        var orsSection = configuration.GetSection(OpenRouteServiceOptions.Section);
        services.Configure<OpenRouteServiceOptions>(orsSection);

        if (!string.IsNullOrWhiteSpace(orsSection[nameof(OpenRouteServiceOptions.ApiKey)]))
        {
            services.AddHttpClient<IRouteGenerator, OpenRouteServiceRouteGenerator>(c => c.Timeout = TimeSpan.FromSeconds(30));
        }
        else
        {
            services.AddSingleton<IRouteGenerator, SyntheticLoopRouteGenerator>();
        }
        return services.AddScoped<RoutePlanningService>();
    }

    public static IEndpointRouteBuilder MapRoutePlanningEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/planning/generate", (GenerateRoutesRequest request, RoutePlanningService service, CancellationToken ct) =>
                service.GenerateAsync(request, ct))
            .WithTags("Route planning")
            .WithSummary("Generate ranked round-trip candidates from a start point and target length")
            .WithDescription($"Preferences: {string.Join(", ", PoiCategory.All)}. Candidates are not stored; save one via POST /api/routes.");
        return app;
    }
}

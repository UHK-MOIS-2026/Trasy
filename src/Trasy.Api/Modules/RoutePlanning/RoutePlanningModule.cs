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
            errors.Add("activityType", "Podporovaná je pouze pěší turistika.");
        if (request.Start is null || !Geo.IsValidLatLon(request.Start.Lat, request.Start.Lon))
            errors.Add("start", "Zadejte platný start trasy.");
        if (request.DistanceKm is < MinDistanceKm or > MaxDistanceKm)
            errors.Add("distanceKm", $"Délka okruhu musí být od {MinDistanceKm} do {MaxDistanceKm} km.");
        if (request.Alternatives is < 1 or > MaxAlternatives)
            errors.Add("alternatives", $"Počet návrhů musí být od 1 do {MaxAlternatives}.");
        if (request.Preferences?.Any(p => p is null) == true)
            errors.Add("preferences", "Preference musí obsahovat pouze podporované kategorie POI.");
        var preferences = (request.Preferences ?? []).OfType<string>().Select(p => p.Trim().ToLowerInvariant()).Distinct().ToList();
        foreach (var unknown in preferences.Where(p => !PoiCategory.All.Contains(p)))
            errors.Add("preferences", $"Neznámá preference '{unknown}'. Povolené: {string.Join(", ", PoiCategory.All)}.");
        errors.ThrowIfAny();

        var targetMeters = request.DistanceKm * 1000;
        var generated = await generator.GenerateLoopsAsync(
            new RouteGenerationRequest(
                Geo.Point(request.Start!.Lat, request.Start.Lon), request.ActivityType, targetMeters, request.Alternatives),
            ct);

        var scored = new List<(GeneratedRoute Route, IReadOnlyList<NearbyPoi> Pois, double Score)>();
        foreach (var route in generated)
        {
            if (!double.IsFinite(route.DistanceMeters) || route.DistanceMeters <= 0)
                throw new ExternalServiceException("Služba plánování tras vrátila neplatnou délku trasy.");
            var pois = await poiProvider.FindNearRouteAsync(route.Geometry, RouteService.PoiSearchRadiusMeters, ct);
            var score = RouteRanker.CalculateScore(targetMeters, route.DistanceMeters, pois.Select(p => p.Poi.Category), preferences);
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
                (int)Math.Round(s.Score),
                GeoJsonLineString.From(s.Route.Geometry),
                PreferredFirst(s.Pois, preferences).Take(RouteService.MaxPoisInResponse).Select(p => new RoutePoiDto(
                    p.Poi.Id, p.Poi.Name, p.Poi.Category, GeoPoint.From(p.Poi.Location), Math.Round(p.DistanceMeters)))
                    .ToList(),
                s.Pois.Count))
            .ToList();
    }

    /// <summary>
    /// Puts POIs of the preferred categories ahead of the others before the response limit is applied,
    /// so that e.g. historic places are not crowded out by dozens of nearer cafés in a town centre.
    /// The order within each group (nearest first from the provider) is preserved.
    /// </summary>
    public static IEnumerable<NearbyPoi> PreferredFirst(IEnumerable<NearbyPoi> pois, IReadOnlyCollection<string> preferences)
    {
        if (preferences.Count == 0) return pois;
        var preferred = new HashSet<string>(preferences, StringComparer.OrdinalIgnoreCase);
        var list = pois as IReadOnlyCollection<NearbyPoi> ?? pois.ToList();
        return list.Where(p => p.Poi.Category is { } c && preferred.Contains(c))
            .Concat(list.Where(p => p.Poi.Category is not { } c || !preferred.Contains(c)));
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
            services.AddHttpClient<OpenRouteServiceRouteGenerator>(c =>
            {
                c.Timeout = TimeSpan.FromSeconds(30);
                c.MaxResponseContentBufferSize = 8 * 1024 * 1024;
            });
            services.AddTransient<IRouteGenerator>(sp => sp.GetRequiredService<OpenRouteServiceRouteGenerator>());
            services.AddTransient<IWaypointRouteGenerator>(sp => sp.GetRequiredService<OpenRouteServiceRouteGenerator>());
        }
        else
        {
            services.AddSingleton<IRouteGenerator, SyntheticLoopRouteGenerator>();
            services.AddSingleton<IWaypointRouteGenerator, UnavailableWaypointRouteGenerator>();
        }
        return services.AddScoped<RoutePlanningService>().AddScoped<RouteRecalculationService>();
    }

    public static IEndpointRouteBuilder MapRoutePlanningEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/planning/generate", (GenerateRoutesRequest request, RoutePlanningService service, CancellationToken ct) =>
                service.GenerateAsync(request, ct))
            .WithTags("Route planning")
            .WithSummary("Generate ranked round-trip candidates from a start point and target length")
            .WithDescription($"Preferences: {string.Join(", ", PoiCategory.All)}. Candidates are not stored; save one via POST /api/routes.");
        app.MapPost("/api/planning/recalculate", (RecalculateRouteRequest request, RouteRecalculationService service, CancellationToken ct) =>
                service.RecalculateAsync(request, ct))
            .WithTags("Route planning")
            .WithSummary("Recalculate a closed hiking loop through selected nearby POIs")
            .WithDescription("Original closed GeoJSON geometry (up to 20000 points, at most 300 km), 1–10 unique stopIds within 500 m of that geometry, target distanceKm 1–200 and optional preferences. Preserves approximate loop shape with intermediate anchors. Visits stops in original traversal order; ORS snaps to paths within 100 m. Requires ORS; no synthetic fallback. Does not store the route. Selected POIs are included before the 50-POI response limit.")
            .ProducesValidationProblem()
            .ProducesProblem(502)
            .ProducesProblem(503);
        return app;
    }
}

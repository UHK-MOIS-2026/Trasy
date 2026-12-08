namespace Trasy.Web.Models;

// Route planning shapes from docs/openapi.json.

public record GeoJsonLineString(string? Type, double[][]? Coordinates);

public record RoutePoiDto(Guid Id, string? Name, string? Category, GeoPoint Location, double DistanceFromRouteMeters);

public record RouteCandidateDto(
    int Rank,
    string? Name,
    string ActivityType,
    double DistanceMeters,
    double DurationSeconds,
    double? ElevationGainMeters,
    int Score,
    GeoJsonLineString Geometry,
    List<RoutePoiDto>? Pois,
    int PoiCount);

public record GenerateRoutesRequest(
    GeoPoint Start,
    string ActivityType,
    double DistanceKm,
    List<string>? Preferences,
    int Alternatives);

public record SaveRouteRequest(
    string? Name,
    string? Description,
    string ActivityType,
    GeoJsonLineString Geometry,
    double? DistanceMeters,
    double? DurationSeconds,
    double? ElevationGainMeters,
    bool IsPublic);

public record SavedRouteDto(Guid Id);

// ProblemDetails / HttpValidationProblemDetails fields documented in docs/openapi.json.
public record ApiProblemDetails(string? Title, string? Detail, Dictionary<string, string[]>? Errors);

// AI planning shapes from docs/openapi.json (/api/ai/plan).
public record AiPlanRequest(string Prompt, GeoPoint? Start = null, int Alternatives = 3);

public record AiPlanResponse(
    string? Status,
    string? Message,
    GenerateRoutesRequest? Parameters,
    List<RouteCandidateDto>? Candidates,
    string? ResolvedStartName = null);

// /api/planning/recalculate: all POI locations and visit order are resolved by the server.
public record RecalculateRouteRequest(GeoJsonLineString Geometry, Guid[] StopIds, double DistanceKm, List<string>? Preferences);
public record RecalculateRouteResponse(RouteCandidateDto Route, List<Guid> OrderedStopIds);

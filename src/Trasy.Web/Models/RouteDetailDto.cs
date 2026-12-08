namespace Trasy.Web.Models;

// docs/openapi.json → RouteDetailDto, UpdateRouteRequest, RateRouteRequest.
public record RouteDetailDto(Guid Id, string? Name, string? Description, string ActivityType,
    double DistanceMeters, double DurationSeconds, double? ElevationGainMeters,
    bool IsPublic, Guid OwnerId, string? OwnerName, GeoPoint Start, GeoJsonLineString Geometry,
    List<RoutePoiDto>? Pois, int PoiCount, double? AverageRating, int RatingCount,
    bool IsFavorite, int? MyRating, DateTime CreatedAt, DateTime UpdatedAt);
public record UpdateRouteRequest(string? Name, string? Description, bool? IsPublic);
public record RateRouteRequest(int Value);

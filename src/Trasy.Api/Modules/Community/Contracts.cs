using Trasy.Api.Shared;

namespace Trasy.Api.Modules.Community;

public record SaveRouteRequest(
    string Name,
    string? Description,
    ActivityType ActivityType,
    GeoJsonLineString Geometry,
    double? DistanceMeters = null,
    double? DurationSeconds = null,
    double? ElevationGainMeters = null,
    bool IsPublic = false);

/// <summary>Partial update; null fields are left unchanged.</summary>
public record UpdateRouteRequest(string? Name = null, string? Description = null, bool? IsPublic = null);

public enum PublicRouteSort
{
    Rating,
    Distance,
    Newest,
}

public record PublicRouteQuery(
    double Lat,
    double Lon,
    double RadiusKm = 10,
    ActivityType? Activity = null,
    double? MinLengthKm = null,
    double? MaxLengthKm = null,
    PublicRouteSort Sort = PublicRouteSort.Rating,
    int Take = 20);

public record RateRouteRequest(int Value);

public record RoutePoiDto(Guid Id, string Name, string Category, GeoPoint Location, double DistanceFromRouteMeters);

public record RouteSummaryDto(
    Guid Id,
    string Name,
    ActivityType ActivityType,
    double DistanceMeters,
    double DurationSeconds,
    bool IsPublic,
    string OwnerName,
    GeoPoint Start,
    double? AverageRating,
    int RatingCount,
    double? DistanceFromSearchOriginMeters,
    DateTime CreatedAt);

public record RouteDetailDto(
    Guid Id,
    string Name,
    string? Description,
    ActivityType ActivityType,
    double DistanceMeters,
    double DurationSeconds,
    double? ElevationGainMeters,
    bool IsPublic,
    Guid OwnerId,
    string OwnerName,
    GeoPoint Start,
    GeoJsonLineString Geometry,
    IReadOnlyList<RoutePoiDto> Pois,
    int PoiCount,
    double? AverageRating,
    int RatingCount,
    bool IsFavorite,
    int? MyRating,
    DateTime CreatedAt,
    DateTime UpdatedAt);

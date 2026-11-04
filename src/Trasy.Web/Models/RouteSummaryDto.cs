namespace Trasy.Web.Models;

/// <summary>Route list item (docs/openapi.json → RouteSummaryDto).</summary>
public record RouteSummaryDto(
    Guid Id,
    string? Name,
    string ActivityType,
    double DistanceMeters,
    double DurationSeconds,
    bool IsPublic,
    string? OwnerName,
    GeoPoint Start,
    double? AverageRating,
    int RatingCount,
    double? DistanceFromSearchOriginMeters,
    DateTime CreatedAt);

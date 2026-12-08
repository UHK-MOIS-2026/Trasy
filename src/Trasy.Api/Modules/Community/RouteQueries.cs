using NetTopologySuite.Geometries;
using Trasy.Api.Shared;

namespace Trasy.Api.Modules.Community;

/// <summary>Translatable projection used by all route list queries (my routes, favorites, community search).</summary>
internal sealed class RouteRow
{
    public Guid Id { get; init; }
    public required string Name { get; init; }
    public ActivityType ActivityType { get; init; }
    public double DistanceMeters { get; init; }
    public double DurationSeconds { get; init; }
    public bool IsPublic { get; init; }
    public required string OwnerName { get; init; }
    public required Point Start { get; init; }
    public double? AverageRating { get; init; }
    public int RatingCount { get; init; }
    public DateTime CreatedAt { get; init; }
}

internal static class RouteQueries
{
    public const string DefaultOwnerName = "Uživatel";

    public static IQueryable<SavedRoute> VisibleTo(this IQueryable<SavedRoute> routes, Guid? viewerId) =>
        routes.Where(r => r.IsPublic || r.OwnerId == viewerId);

    public static IQueryable<RouteRow> ToRows(this IQueryable<SavedRoute> routes) =>
        routes.Select(r => new RouteRow
        {
            Id = r.Id,
            Name = r.Name,
            ActivityType = r.ActivityType,
            DistanceMeters = r.DistanceMeters,
            DurationSeconds = r.DurationSeconds,
            IsPublic = r.IsPublic,
            OwnerName = r.Owner.DisplayName ?? DefaultOwnerName,
            Start = r.StartLocation,
            AverageRating = r.Ratings.Average(x => (double?)x.Value),
            RatingCount = r.Ratings.Count,
            CreatedAt = r.CreatedAt,
        });

    public static RouteSummaryDto ToDto(this RouteRow row, Point? origin = null) => new(
        row.Id,
        row.Name,
        row.ActivityType,
        Math.Round(row.DistanceMeters),
        Math.Round(row.DurationSeconds),
        row.IsPublic,
        row.OwnerName,
        GeoPoint.From(row.Start),
        row.AverageRating is { } avg ? Math.Round(avg, 2) : null,
        row.RatingCount,
        origin is null ? null : Math.Round(Geo.HaversineMeters(origin.Coordinate, row.Start.Coordinate)),
        row.CreatedAt);
}

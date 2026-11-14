using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using Trasy.Api.Infrastructure.Persistence;
using Trasy.Api.Modules.Places;
using Trasy.Api.Shared;

namespace Trasy.Api.Modules.Community;

/// <summary>Use cases for saved routes. Shared by the REST API and (later) the MCP tools.</summary>
public sealed class RouteService(AppDbContext db, IPoiProvider poiProvider)
{
    public const double PoiSearchRadiusMeters = 500;

    /// <summary>Responses list at most this many (nearest) POIs; the total is returned as PoiCount.</summary>
    public const int MaxPoisInResponse = 50;
    public const double MaxSearchRadiusKm = 100;
    public const int MaxPageSize = 100;

    public async Task<RouteDetailDto> SaveAsync(Guid ownerId, SaveRouteRequest request, CancellationToken ct)
    {
        var errors = new ValidationErrors();
        if (request.ActivityType != ActivityType.Hiking)
            errors.Add("activityType", "Only Hiking is supported.");
        ValidateName(request.Name, errors);
        ValidateDescription(request.Description, errors);
        if (request.DistanceMeters is <= 0) errors.Add("distanceMeters", "Must be positive.");
        if (request.DurationSeconds is <= 0) errors.Add("durationSeconds", "Must be positive.");
        LineString? line = null;
        if (request.Geometry is null) errors.Add("geometry", "Geometry is required.");
        else line = request.Geometry.ToLineString(errors, "geometry");
        errors.ThrowIfAny();

        var distance = request.DistanceMeters ?? Geo.LengthMeters(line!);
        var route = new SavedRoute
        {
            OwnerId = ownerId,
            Name = request.Name.Trim(),
            Description = request.Description?.Trim(),
            ActivityType = request.ActivityType,
            DistanceMeters = distance,
            DurationSeconds = request.DurationSeconds
                              ?? ActivitySpeeds.EstimateDurationSeconds(request.ActivityType, distance),
            ElevationGainMeters = request.ElevationGainMeters,
            Geometry = line!,
            StartLocation = line!.StartPoint,
            IsPublic = request.IsPublic,
        };

        var nearby = await poiProvider.FindNearRouteAsync(line!, PoiSearchRadiusMeters, ct);
        route.Pois = nearby
            .Select(n => new RoutePoi { PoiId = n.Poi.Id, DistanceFromRouteMeters = n.DistanceMeters })
            .ToList();

        db.Routes.Add(route);
        await db.SaveChangesAsync(ct);

        return await GetAsync(route.Id, ownerId, ct);
    }

    /// <summary>Returns a route visible to the viewer (public, or owned by the viewer).</summary>
    public async Task<RouteDetailDto> GetAsync(Guid routeId, Guid? viewerId, CancellationToken ct)
    {
        var row = await db.Routes.AsNoTracking()
            .Where(r => r.Id == routeId)
            .VisibleTo(viewerId)
            .Select(r => new
            {
                Route = r,
                OwnerName = r.Owner.DisplayName ?? r.Owner.UserName ?? "",
                AverageRating = r.Ratings.Average(x => (double?)x.Value),
                RatingCount = r.Ratings.Count,
                IsFavorite = r.Favorites.Any(f => f.UserId == viewerId),
                MyRating = r.Ratings.Where(x => x.UserId == viewerId).Select(x => (int?)x.Value).FirstOrDefault(),
                PoiCount = r.Pois.Count,
                Pois = r.Pois.OrderBy(p => p.DistanceFromRouteMeters)
                    .Take(MaxPoisInResponse)
                    .Select(p => new { p.Poi.Id, p.Poi.Name, p.Poi.Category, p.Poi.Location, p.DistanceFromRouteMeters })
                    .ToList(),
            })
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException($"Route {routeId} was not found.");

        var route = row.Route;
        return new RouteDetailDto(
            route.Id,
            route.Name,
            route.Description,
            route.ActivityType,
            Math.Round(route.DistanceMeters),
            Math.Round(route.DurationSeconds),
            route.ElevationGainMeters,
            route.IsPublic,
            route.OwnerId,
            row.OwnerName,
            GeoPoint.From(route.StartLocation),
            GeoJsonLineString.From(route.Geometry),
            row.Pois.Select(p => new RoutePoiDto(
                p.Id, p.Name, p.Category, GeoPoint.From(p.Location), Math.Round(p.DistanceFromRouteMeters))).ToList(),
            row.PoiCount,
            row.AverageRating is { } avg ? Math.Round(avg, 2) : null,
            row.RatingCount,
            row.IsFavorite,
            row.MyRating,
            route.CreatedAt,
            route.UpdatedAt);
    }

    public async Task<IReadOnlyList<RouteSummaryDto>> GetOwnedAsync(Guid ownerId, CancellationToken ct)
    {
        var rows = await db.Routes.AsNoTracking()
            .Where(r => r.OwnerId == ownerId)
            .OrderByDescending(r => r.CreatedAt)
            .ToRows()
            .ToListAsync(ct);
        return rows.Select(r => r.ToDto()).ToList();
    }

    public async Task<RouteDetailDto> UpdateAsync(
        Guid routeId, Guid userId, UpdateRouteRequest request, CancellationToken ct)
    {
        var errors = new ValidationErrors();
        if (request.Name is not null) ValidateName(request.Name, errors);
        ValidateDescription(request.Description, errors);
        errors.ThrowIfAny();

        var route = await FindOwnedAsync(routeId, userId, ct);
        if (request.Name is not null) route.Name = request.Name.Trim();
        if (request.Description is not null) route.Description = request.Description.Trim();
        if (request.IsPublic is { } isPublic) route.IsPublic = isPublic;
        route.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        return await GetAsync(routeId, userId, ct);
    }

    public async Task DeleteAsync(Guid routeId, Guid userId, CancellationToken ct)
    {
        var route = await FindOwnedAsync(routeId, userId, ct);
        db.Routes.Remove(route);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Community search: public routes whose start lies within the radius around a point.</summary>
    public async Task<IReadOnlyList<RouteSummaryDto>> SearchPublicAsync(PublicRouteQuery query, CancellationToken ct)
    {
        var errors = new ValidationErrors();
        if (query.Activity is { } requestedActivity && requestedActivity != ActivityType.Hiking)
            errors.Add("activity", "Only Hiking is supported.");
        if (!Geo.IsValidLatLon(query.Lat, query.Lon)) errors.Add("lat/lon", "Invalid coordinates.");
        if (query.RadiusKm is <= 0 or > MaxSearchRadiusKm)
            errors.Add("radiusKm", $"Must be between 0 and {MaxSearchRadiusKm} km.");
        if (query.Take is < 1 or > MaxPageSize) errors.Add("take", $"Must be between 1 and {MaxPageSize}.");
        if (query.MinLengthKm > query.MaxLengthKm)
            errors.Add("minLengthKm", "Must not be greater than maxLengthKm.");
        errors.ThrowIfAny();

        var origin = Geo.Point(query.Lat, query.Lon);
        var radiusMeters = query.RadiusKm * 1000;

        var routes = db.Routes.AsNoTracking()
            .Where(r => r.IsPublic && r.StartLocation.IsWithinDistance(origin, radiusMeters));
        if (query.Activity is { } activity) routes = routes.Where(r => r.ActivityType == activity);
        if (query.MinLengthKm is { } min) routes = routes.Where(r => r.DistanceMeters >= min * 1000);
        if (query.MaxLengthKm is { } max) routes = routes.Where(r => r.DistanceMeters <= max * 1000);

        routes = query.Sort switch
        {
            PublicRouteSort.Distance => routes.OrderBy(r => r.StartLocation.Distance(origin)),
            PublicRouteSort.Newest => routes.OrderByDescending(r => r.CreatedAt),
            _ => routes
                .OrderByDescending(r => r.Ratings.Average(x => (double?)x.Value) ?? 0)
                .ThenByDescending(r => r.Ratings.Count),
        };

        var rows = await routes.Take(query.Take).ToRows().ToListAsync(ct);
        return rows.Select(r => r.ToDto(origin)).ToList();
    }

    private async Task<SavedRoute> FindOwnedAsync(Guid routeId, Guid userId, CancellationToken ct)
    {
        var route = await db.Routes.FirstOrDefaultAsync(r => r.Id == routeId, ct);
        if (route is null || (!route.IsPublic && route.OwnerId != userId))
            throw new NotFoundException($"Route {routeId} was not found.");
        if (route.OwnerId != userId)
            throw new ForbiddenException("Only the owner can modify this route.");
        return route;
    }

    private static void ValidateName(string? name, ValidationErrors errors)
    {
        if (string.IsNullOrWhiteSpace(name)) errors.Add("name", "Name is required.");
        else if (name.Trim().Length > SavedRoute.NameMaxLength)
            errors.Add("name", $"Name must be at most {SavedRoute.NameMaxLength} characters.");
    }

    private static void ValidateDescription(string? description, ValidationErrors errors)
    {
        if (description?.Trim().Length > SavedRoute.DescriptionMaxLength)
            errors.Add("description", $"Description must be at most {SavedRoute.DescriptionMaxLength} characters.");
    }
}

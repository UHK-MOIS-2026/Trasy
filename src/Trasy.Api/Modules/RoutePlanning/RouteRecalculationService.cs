using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using NetTopologySuite.LinearReferencing;
using Trasy.Api.Infrastructure.Persistence;
using Trasy.Api.Modules.Community;
using Trasy.Api.Modules.Places;
using Trasy.Api.Shared;

namespace Trasy.Api.Modules.RoutePlanning;

public record RecalculateRouteRequest(GeoJsonLineString Geometry, Guid[] StopIds, double DistanceKm, string[]? Preferences = null);
public record RecalculateRouteResponse(RouteCandidateDto Route, IReadOnlyList<Guid> OrderedStopIds);

/// <summary>Preserves the original loop approximately while adding real routing waypoints for chosen nearby places.</summary>
public sealed class RouteRecalculationService(AppDbContext db, IWaypointRouteGenerator generator, IPoiProvider poiProvider)
{
    public const int MaxStops = 10;
    public const int MaxGeometryPoints = 20_000;
    public const double MaxSnapDistanceMeters = 100;
    private const int AnchorSections = 8;

    public async Task<RecalculateRouteResponse> RecalculateAsync(RecalculateRouteRequest request, CancellationToken ct)
    {
        var errors = new ValidationErrors();
        LineString? original = null;
        if (request.Geometry is null) errors.Add("geometry", "Původní okruh je povinný.");
        else if (request.Geometry.Coordinates is { Length: > MaxGeometryPoints })
            errors.Add("geometry", $"Geometrie smí mít nejvýše {MaxGeometryPoints} bodů.");
        else original = request.Geometry.ToLineString(errors, "geometry");
        if (original is not null && (original.NumPoints < 3 || Geo.HaversineMeters(original.StartPoint.Coordinate, original.EndPoint.Coordinate) > 1 ||
            Geo.LengthMeters(original) is <= 0 or > 300_000))
            errors.Add("geometry", "Použijte uzavřený původní okruh s kladnou délkou nejvýše 300 km.");
        if (request.StopIds is not { Length: >= 1 and <= MaxStops } || request.StopIds.Any(id => id == Guid.Empty) ||
            request.StopIds.Distinct().Count() != request.StopIds.Length)
            errors.Add("stopIds", $"Vyberte 1 až {MaxStops} různých zastávek.");
        if (!double.IsFinite(request.DistanceKm) || request.DistanceKm is < 1 or > 200)
            errors.Add("distanceKm", "Požadovaná délka musí být 1 až 200 km.");
        var preferences = (request.Preferences ?? []).Where(p => p is not null).Select(p => p.Trim().ToLowerInvariant()).Distinct().ToArray();
        if (request.Preferences?.Any(p => p is null) == true || preferences.Any(p => !PoiCategory.All.Contains(p)))
            errors.Add("preferences", "Použijte pouze podporované kategorie POI.");
        errors.ThrowIfAny();

        // All spatial comparisons happen in PostGIS geography, i.e. metres rather than NTS degrees.
        var stopIds = request.StopIds!;
        var stops = await db.Pois.AsNoTracking()
            .Where(p => stopIds.Contains(p.Id) && p.Location.IsWithinDistance(original!, RouteService.PoiSearchRadiusMeters))
            .ToListAsync(ct);
        if (stops.Count != stopIds.Length)
            ValidationErrors.Throw("stopIds", "Některá zastávka neexistuje nebo není do 500 m od původní trasy. Vyberte zastávky znovu.");
        var indexed = new LengthIndexedLine(original);
        // Projection is used only to retain traversal order, never for metric proximity checks.
        var orderedStops = stops.Select(p => (Poi: p, Position: indexed.Project(p.Location.Coordinate)))
            .OrderBy(p => p.Position).ThenBy(p => p.Poi.Id).ToArray();
        var nodes = Enumerable.Range(1, AnchorSections - 1)
            .Select(i => (Position: indexed.EndIndex * i / AnchorSections, Coordinate: indexed.ExtractPoint(indexed.EndIndex * i / AnchorSections)))
            .Concat(orderedStops.Select(p => (p.Position, Coordinate: p.Poi.Location.Coordinate)))
            .OrderBy(p => p.Position).Select(p => p.Coordinate);
        List<Coordinate> waypoints = [original!.StartPoint.Coordinate];
        foreach (var node in nodes)
            if (!waypoints[^1].Equals2D(node)) waypoints.Add(node);
        waypoints.Add(original.StartPoint.Coordinate);
        var generated = await generator.GenerateThroughAsync(new(waypoints, ActivityType.Hiking), ct);
        if (generated.Geometry is not { NumPoints: >= 3 } line ||
            line.Coordinates.Any(c => !Geo.IsValidLatLon(c.Y, c.X)) ||
            !double.IsFinite(generated.DistanceMeters) || generated.DistanceMeters is <= 0 or > 500_000 ||
            !double.IsFinite(generated.DurationSeconds) || generated.DurationSeconds is <= 0 or > 2_592_000 ||
            generated.ElevationGainMeters is { } ascent && (!double.IsFinite(ascent) || ascent < 0) ||
            Geo.HaversineMeters(line.StartPoint.Coordinate, line.EndPoint.Coordinate) > 1 ||
            Geo.HaversineMeters(original.StartPoint.Coordinate, line.StartPoint.Coordinate) > MaxSnapDistanceMeters)
            throw new ExternalServiceException("Routing nevrátil platný okruh se zachovaným startem.");
        var near = await poiProvider.FindNearRouteAsync(line, RouteService.PoiSearchRadiusMeters, ct);
        var byId = near.ToDictionary(p => p.Poi.Id);
        if (stopIds.Any(id => !byId.TryGetValue(id, out var poi) || poi.DistanceMeters > MaxSnapDistanceMeters))
            throw new ExternalServiceException("Routing nevedl trasu dostatečně blízko všem vybraným zastávkám. Upravte výběr.");
        var orderedIds = orderedStops.Select(p => p.Poi.Id).ToArray();
        var display = orderedIds.Select(id => byId[id])
            .Concat(RoutePlanningService.PreferredFirst(near.Where(p => !stopIds.Contains(p.Poi.Id)), preferences))
            .Take(RouteService.MaxPoisInResponse)
            .Select(p => new RoutePoiDto(p.Poi.Id, p.Poi.Name, p.Poi.Category, GeoPoint.From(p.Poi.Location), Math.Round(p.DistanceMeters))).ToArray();
        return new(new(1, "Trasa přes vybrané zastávky", ActivityType.Hiking,
            Math.Round(generated.DistanceMeters), Math.Round(generated.DurationSeconds), generated.ElevationGainMeters,
            RouteRanker.Score(request.DistanceKm * 1000, generated.DistanceMeters, near.Select(p => p.Poi.Category), preferences),
            GeoJsonLineString.From(line), display, near.Count), orderedIds);
    }
}

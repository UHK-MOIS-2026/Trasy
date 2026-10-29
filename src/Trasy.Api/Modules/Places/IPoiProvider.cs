using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using Trasy.Api.Infrastructure.Persistence;

namespace Trasy.Api.Modules.Places;

public record NearbyPoi(Poi Poi, double DistanceMeters);

/// <summary>
/// Source of POIs along a route. The demo implementation queries the local PostGIS table;
/// an Overpass-backed implementation can later fetch from OSM and cache into the same table.
/// </summary>
public interface IPoiProvider
{
    Task<IReadOnlyList<NearbyPoi>> FindNearRouteAsync(LineString route, double maxDistanceMeters, CancellationToken ct);
}

public sealed class DatabasePoiProvider(AppDbContext db) : IPoiProvider
{
    public async Task<IReadOnlyList<NearbyPoi>> FindNearRouteAsync(
        LineString route, double maxDistanceMeters, CancellationToken ct)
    {
        // Columns are geography, so ST_DWithin / ST_Distance work in meters.
        var rows = await db.Pois.AsNoTracking()
            .Where(p => p.Location.IsWithinDistance(route, maxDistanceMeters))
            .Select(p => new { Poi = p, Distance = p.Location.Distance(route) })
            .OrderBy(x => x.Distance)
            .ToListAsync(ct);

        return rows.Select(r => new NearbyPoi(r.Poi, r.Distance)).ToList();
    }
}

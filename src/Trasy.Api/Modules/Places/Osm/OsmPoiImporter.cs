using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using OsmSharp;
using OsmSharp.Streams;
using Trasy.Api.Infrastructure.Persistence;
using Trasy.Api.Modules.Community;

namespace Trasy.Api.Modules.Places.Osm;

public sealed record OsmImportOptions(bool RemoveDemoPois = true, bool RemoveMissingOsmPois = true);

public sealed record OsmImportResult(int Imported, int Removed, int RouteLinks);

/// <summary>
/// Loads POIs from an OSM extract into the "pois" table in one transaction:
/// bulk COPY into a staging table → upsert by external_id → delete OSM POIs no longer present
/// → recompute route_pois for all saved routes. Safe to re-run with a fresher extract.
/// </summary>
public sealed class OsmPoiImporter(AppDbContext db, ILogger<OsmPoiImporter> logger)
{
    public Task<OsmImportResult> ImportPbfAsync(string pbfPath, OsmImportOptions options, CancellationToken ct) =>
        ImportAsync(() => ReadPbf(pbfPath), options, ct);

    public async Task<OsmImportResult> ImportAsync(
        Func<IEnumerable<OsmGeo>> openSource, OsmImportOptions options, CancellationToken ct)
    {
        var pois = OsmPoiExtractor.Extract(openSource, logger);

        db.Database.SetCommandTimeout(TimeSpan.FromMinutes(10));
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();

        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TEMP TABLE poi_import (
                external_id text PRIMARY KEY,
                name text NOT NULL,
                category text NOT NULL,
                lon double precision NOT NULL,
                lat double precision NOT NULL,
                metadata jsonb
            ) ON COMMIT DROP
            """, ct);

        await using (var writer = await connection.BeginBinaryImportAsync(
                         "COPY poi_import (external_id, name, category, lon, lat, metadata) FROM STDIN (FORMAT BINARY)", ct))
        {
            foreach (var poi in pois)
            {
                await writer.StartRowAsync(ct);
                await writer.WriteAsync(poi.ExternalId, NpgsqlDbType.Text, ct);
                await writer.WriteAsync(poi.Name, NpgsqlDbType.Text, ct);
                await writer.WriteAsync(poi.Category, NpgsqlDbType.Text, ct);
                await writer.WriteAsync(poi.Lon, NpgsqlDbType.Double, ct);
                await writer.WriteAsync(poi.Lat, NpgsqlDbType.Double, ct);
                await writer.WriteAsync(poi.TagsJson, NpgsqlDbType.Jsonb, ct);
            }
            await writer.CompleteAsync(ct);
        }

        var imported = await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO pois (id, external_id, name, category, location, metadata)
            SELECT gen_random_uuid(), external_id, name, category,
                   ST_SetSRID(ST_MakePoint(lon, lat), 4326)::geography, metadata
            FROM poi_import
            ON CONFLICT (external_id) DO UPDATE
                SET name = EXCLUDED.name,
                    category = EXCLUDED.category,
                    location = EXCLUDED.location,
                    metadata = EXCLUDED.metadata
            """, ct);

        var removed = 0;
        if (options.RemoveMissingOsmPois)
        {
            removed = await db.Database.ExecuteSqlRawAsync(
                """
                DELETE FROM pois p
                WHERE p.external_id LIKE 'osm:%'
                  AND NOT EXISTS (SELECT 1 FROM poi_import i WHERE i.external_id = p.external_id)
                """, ct);
        }
        if (options.RemoveDemoPois)
        {
            removed += await db.Database.ExecuteSqlRawAsync("DELETE FROM pois WHERE external_id LIKE 'demo:%'", ct);
        }

        var routeLinks = await RefreshRoutePoisAsync(ct);
        await transaction.CommitAsync(ct);

        logger.LogInformation("OSM import finished: {Imported:N0} upserted, {Removed:N0} removed, {Links:N0} route-POI links",
            imported, removed, routeLinks);
        return new OsmImportResult(imported, removed, routeLinks);
    }

    /// <summary>Re-links every saved route with the POIs within <see cref="RouteService.PoiSearchRadiusMeters"/>.</summary>
    private async Task<int> RefreshRoutePoisAsync(CancellationToken ct)
    {
        await db.Database.ExecuteSqlRawAsync("DELETE FROM route_pois", ct);
        return await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO route_pois (route_id, poi_id, distance_from_route_meters)
            SELECT r.id, p.id, ST_Distance(r.geometry, p.location)
            FROM routes r
            JOIN pois p ON ST_DWithin(r.geometry, p.location, {0})
            """,
            [RouteService.PoiSearchRadiusMeters], ct);
    }

    private static IEnumerable<OsmGeo> ReadPbf(string path)
    {
        using var stream = File.OpenRead(path);
        foreach (var element in new PBFOsmStreamSource(stream))
        {
            yield return element;
        }
    }
}

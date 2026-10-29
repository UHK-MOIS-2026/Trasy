using System.Text.Json;
using NetTopologySuite.Geometries;
using OsmSharp;
using Trasy.Api.Shared;

namespace Trasy.Api.Modules.Places.Osm;

public sealed record OsmPoi(string ExternalId, string Name, string Category, double Lat, double Lon, string TagsJson);

/// <summary>
/// Extracts POIs from an OSM stream (nodes and ways; relations are skipped).
/// Needs two passes over the source so memory stays small: pass 1 collects POI nodes and POI ways,
/// pass 2 resolves only the coordinates of nodes referenced by POI ways.
/// Assumes the usual PBF order (nodes, then ways, then relations), as produced by Geofabrik.
/// </summary>
public static class OsmPoiExtractor
{
    private const int ProgressEvery = 20_000_000;

    public static List<OsmPoi> Extract(Func<IEnumerable<OsmGeo>> openSource, ILogger logger)
    {
        var pois = new List<OsmPoi>();
        var poiWays = new List<(long Id, long[] NodeIds, string Category, string Name, string TagsJson)>();
        var neededNodes = new HashSet<long>();

        long seen = 0;
        foreach (var element in openSource())
        {
            if (++seen % ProgressEvery == 0) logger.LogInformation("Pass 1: {Count:N0} elements read", seen);
            if (element is Relation) break;
            if (element.Id is not { } id || TryMap(element) is not { } mapped) continue;

            switch (element)
            {
                case Node { Latitude: { } lat, Longitude: { } lon }:
                    pois.Add(new OsmPoi($"osm:node/{id}", mapped.Name, mapped.Category, lat, lon, mapped.TagsJson));
                    break;
                case Way { Nodes.Length: >= 2 } way:
                    poiWays.Add((id, way.Nodes, mapped.Category, mapped.Name, mapped.TagsJson));
                    neededNodes.UnionWith(way.Nodes);
                    break;
            }
        }
        logger.LogInformation("Pass 1 done: {Elements:N0} elements, {Nodes:N0} POI nodes, {Ways:N0} POI ways",
            seen, pois.Count, poiWays.Count);

        if (poiWays.Count == 0) return pois;

        var coordinates = new Dictionary<long, Coordinate>(neededNodes.Count);
        foreach (var element in openSource())
        {
            if (element is not Node node) break;
            if (node is { Id: { } id, Latitude: { } lat, Longitude: { } lon } && neededNodes.Contains(id))
                coordinates[id] = new Coordinate(lon, lat);
        }

        foreach (var way in poiWays)
        {
            var wayCoordinates = way.NodeIds
                .Select(n => coordinates.GetValueOrDefault(n))
                .OfType<Coordinate>()
                .ToArray();
            if (RepresentativePoint(wayCoordinates) is not { } point) continue;
            pois.Add(new OsmPoi($"osm:way/{way.Id}", way.Name, way.Category, point.Y, point.X, way.TagsJson));
        }
        logger.LogInformation("Pass 2 done: {Count:N0} POIs in total", pois.Count);
        return pois;
    }

    /// <summary>A point inside closed ways (areas), the middle vertex for open ways.</summary>
    public static Coordinate? RepresentativePoint(Coordinate[] coordinates)
    {
        if (coordinates.Length == 0) return null;
        if (coordinates.Length >= 4 && coordinates[0].Equals2D(coordinates[^1]))
        {
            try
            {
                var polygon = Geo.Factory.CreatePolygon(coordinates);
                return polygon.InteriorPoint.Coordinate;
            }
            catch (ArgumentException)
            {
                // Malformed ring – fall back to the middle vertex.
            }
        }
        return coordinates[coordinates.Length / 2];
    }

    private static (string Category, string Name, string TagsJson)? TryMap(OsmGeo element)
    {
        if (element.Tags is not { Count: > 0 } tags) return null;
        if (!tags.Any(t => OsmPoiMapper.RelevantKeys.Contains(t.Key))) return null;

        var dictionary = new Dictionary<string, string>(tags.Count);
        foreach (var tag in tags) dictionary[tag.Key] = tag.Value;

        return OsmPoiMapper.Map(dictionary) is { } mapped
            ? (mapped.Category, mapped.Name, JsonSerializer.Serialize(dictionary))
            : null;
    }
}

using NetTopologySuite.Geometries;

namespace Trasy.Api.Modules.Places;

/// <summary>Point of interest, e.g. a viewpoint or a castle. Later imported/cached from OpenStreetMap (Overpass).</summary>
public class Poi
{
    public Guid Id { get; set; }

    /// <summary>Stable id in the source system, e.g. "osm:node/123456" or "demo:bila-vez".</summary>
    public required string ExternalId { get; set; }

    public required string Name { get; set; }

    /// <summary>One of <see cref="PoiCategory.All"/>.</summary>
    public required string Category { get; set; }

    public required Point Location { get; set; }

    /// <summary>Raw source attributes (e.g. OSM tags) stored as jsonb.</summary>
    public string? Metadata { get; set; }
}

public static class PoiCategory
{
    public const string Nature = "nature";
    public const string Viewpoint = "viewpoint";
    public const string Historic = "historic";
    public const string Culture = "culture";
    public const string Water = "water";
    public const string Food = "food";

    public static readonly IReadOnlySet<string> All =
        new HashSet<string>([Nature, Viewpoint, Historic, Culture, Water, Food], StringComparer.OrdinalIgnoreCase);
}

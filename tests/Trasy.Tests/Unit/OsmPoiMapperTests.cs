using Microsoft.Extensions.Logging.Abstractions;
using NetTopologySuite.Geometries;
using OsmSharp;
using OsmSharp.Tags;
using Trasy.Api.Modules.Places;
using Trasy.Api.Modules.Places.Osm;

namespace Trasy.Tests.Unit;

public class OsmPoiMapperTests
{
    [Theory]
    [InlineData("tourism", "viewpoint", PoiCategory.Viewpoint)]
    [InlineData("historic", "castle", PoiCategory.Historic)]
    [InlineData("tourism", "museum", PoiCategory.Culture)]
    [InlineData("natural", "peak", PoiCategory.Nature)]
    [InlineData("natural", "water", PoiCategory.Water)]
    [InlineData("amenity", "cafe", PoiCategory.Food)]
    public void Maps_KnownTags(string key, string value, string expectedCategory)
    {
        var result = OsmPoiMapper.Map(Tags((key, value), ("name", "Something")));

        Assert.Equal((expectedCategory, "Something"), result);
    }

    [Fact]
    public void ObservationTower_IsViewpoint_ButOtherTowersAreIgnored()
    {
        Assert.Equal((PoiCategory.Viewpoint, "Rozhledna"),
            OsmPoiMapper.Map(Tags(("man_made", "tower"), ("tower:type", "observation"))));
        Assert.Null(OsmPoiMapper.Map(Tags(("man_made", "tower"), ("tower:type", "communication"), ("name", "Vysílač"))));
    }

    [Fact]
    public void Unnamed_IsSkipped_UnlessRuleHasFallbackName()
    {
        Assert.Null(OsmPoiMapper.Map(Tags(("historic", "castle"))));
        Assert.Equal((PoiCategory.Viewpoint, "Vyhlídka"), OsmPoiMapper.Map(Tags(("tourism", "viewpoint"))));
    }

    [Fact]
    public void PrefersCzechName_AndIgnoresIrrelevantObjects()
    {
        Assert.Equal("Sněžka",
            OsmPoiMapper.Map(Tags(("natural", "peak"), ("name", "Śnieżka"), ("name:cs", "Sněžka")))?.Name);
        Assert.Null(OsmPoiMapper.Map(Tags(("historic", "wayside_cross"), ("name", "Kříž"))));
        Assert.Null(OsmPoiMapper.Map(Tags(("highway", "residential"), ("name", "Hlavní"))));
    }

    [Fact]
    public void Extractor_ReadsNodesAndWays_AndSkipsRelations()
    {
        OsmGeo[] data =
        [
            Node(1, 50.0, 15.0, ("tourism", "viewpoint"), ("name", "Vyhlídka nad lesem")),
            Node(2, 50.0, 15.0),
            Node(3, 50.0, 15.01),
            Node(4, 50.01, 15.01),
            Node(5, 50.01, 15.0),
            Node(6, 51.0, 16.0, ("amenity", "bench")),
            new Way { Id = 10, Nodes = [2, 3, 4, 5, 2], Tags = new TagsCollection(new Tag("natural", "water"), new Tag("name", "Rybník")) },
            new Way { Id = 11, Nodes = [2, 3], Tags = new TagsCollection(new Tag("highway", "path")) },
            new Relation { Id = 20, Tags = new TagsCollection(new Tag("leisure", "nature_reserve"), new Tag("name", "Rezervace")) },
        ];

        var pois = OsmPoiExtractor.Extract(() => data, NullLogger.Instance);

        Assert.Equal(["osm:node/1", "osm:way/10"], pois.Select(p => p.ExternalId));
        var pond = pois[1];
        Assert.Equal(PoiCategory.Water, pond.Category);
        Assert.InRange(pond.Lat, 50.0, 50.01);
        Assert.InRange(pond.Lon, 15.0, 15.01);
        Assert.Contains("\"natural\":\"water\"", pond.TagsJson);
    }

    [Fact]
    public void RepresentativePoint_IsInsideArea_OrMiddleOfLine()
    {
        Coordinate[] ring = [new(0, 0), new(2, 0), new(2, 2), new(0, 2), new(0, 0)];
        Coordinate[] line = [new(0, 0), new(1, 1), new(2, 2)];

        var inside = OsmPoiExtractor.RepresentativePoint(ring)!;

        Assert.InRange(inside.X, 0.0, 2.0);
        Assert.InRange(inside.Y, 0.0, 2.0);
        Assert.Equal(new Coordinate(1, 1), OsmPoiExtractor.RepresentativePoint(line));
        Assert.Null(OsmPoiExtractor.RepresentativePoint([]));
    }

    private static Dictionary<string, string> Tags(params (string Key, string Value)[] tags) =>
        tags.ToDictionary(t => t.Key, t => t.Value);

    private static Node Node(long id, double lat, double lon, params (string Key, string Value)[] tags) => new()
    {
        Id = id,
        Latitude = lat,
        Longitude = lon,
        Tags = tags.Length == 0 ? null : new TagsCollection(tags.Select(t => new Tag(t.Key, t.Value))),
    };
}

using NetTopologySuite.Geometries;
using Trasy.Api.Shared;

namespace Trasy.Tests.Unit;

public class GeoTests
{
    [Fact]
    public void Haversine_OneDegreeOfLatitude_IsAbout111Km()
    {
        var distance = Geo.HaversineMeters(new Coordinate(15.8, 50), new Coordinate(15.8, 51));

        Assert.InRange(distance, 111_000, 111_400);
    }

    [Fact]
    public void Destination_ThenHaversine_RoundTripsDistance()
    {
        var origin = new Coordinate(15.8328, 50.2092);

        var target = Geo.Destination(origin, bearingDegrees: 73, distanceMeters: 5_000);

        Assert.Equal(5_000, Geo.HaversineMeters(origin, target), precision: 0);
    }

    [Fact]
    public void GeoJsonLineString_RejectsInvalidInput()
    {
        var errors = new ValidationErrors();

        var line = new GeoJsonLineString("LineString", [[15.8, 50.2], [200, 50.2]]).ToLineString(errors, "geometry");

        Assert.Null(line);
        Assert.Throws<DomainValidationException>(errors.ThrowIfAny);
    }

    [Fact]
    public void GeoJsonLineString_RoundTripsCoordinatesAsLonLat()
    {
        var errors = new ValidationErrors();
        var input = new GeoJsonLineString("LineString", [[15.8328, 50.2092], [15.84, 50.21]]);

        var line = input.ToLineString(errors, "geometry")!;

        Assert.Equal(50.2092, line.StartPoint.Y);
        Assert.Equal(15.8328, line.StartPoint.X);
        Assert.Equal(Geo.Srid, line.SRID);
        Assert.Equal(input.Coordinates, GeoJsonLineString.From(line).Coordinates);
    }
}

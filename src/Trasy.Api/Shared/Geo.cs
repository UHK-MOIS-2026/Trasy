using NetTopologySuite;
using NetTopologySuite.Geometries;

namespace Trasy.Api.Shared;

/// <summary>
/// Geometry helpers. All geometries use WGS 84 (SRID 4326); NTS coordinates are X = longitude, Y = latitude.
/// </summary>
public static class Geo
{
    public const int Srid = 4326;
    private const double EarthRadiusMeters = 6_371_008.8;

    public static readonly GeometryFactory Factory = NtsGeometryServices.Instance.CreateGeometryFactory(Srid);

    public static Point Point(double lat, double lon) => Factory.CreatePoint(new Coordinate(lon, lat));

    public static LineString LineString(IEnumerable<Coordinate> coordinates) =>
        Factory.CreateLineString(coordinates.ToArray());

    public static bool IsValidLatLon(double lat, double lon) =>
        lat is >= -90 and <= 90 && lon is >= -180 and <= 180;

    /// <summary>Great-circle distance between two coordinates in meters.</summary>
    public static double HaversineMeters(Coordinate a, Coordinate b)
    {
        var dLat = ToRadians(b.Y - a.Y);
        var dLon = ToRadians(b.X - a.X);
        var h = Math.Pow(Math.Sin(dLat / 2), 2) +
                Math.Cos(ToRadians(a.Y)) * Math.Cos(ToRadians(b.Y)) * Math.Pow(Math.Sin(dLon / 2), 2);
        return 2 * EarthRadiusMeters * Math.Asin(Math.Min(1, Math.Sqrt(h)));
    }

    public static double LengthMeters(LineString line)
    {
        var total = 0.0;
        for (var i = 1; i < line.NumPoints; i++)
        {
            total += HaversineMeters(line.GetCoordinateN(i - 1), line.GetCoordinateN(i));
        }
        return total;
    }

    /// <summary>Coordinate reached by travelling <paramref name="distanceMeters"/> from origin along a bearing.</summary>
    public static Coordinate Destination(Coordinate origin, double bearingDegrees, double distanceMeters)
    {
        var angular = distanceMeters / EarthRadiusMeters;
        var bearing = ToRadians(bearingDegrees);
        var lat1 = ToRadians(origin.Y);
        var lon1 = ToRadians(origin.X);

        var lat2 = Math.Asin(Math.Sin(lat1) * Math.Cos(angular) +
                             Math.Cos(lat1) * Math.Sin(angular) * Math.Cos(bearing));
        var lon2 = lon1 + Math.Atan2(Math.Sin(bearing) * Math.Sin(angular) * Math.Cos(lat1),
                                     Math.Cos(angular) - Math.Sin(lat1) * Math.Sin(lat2));

        return new Coordinate(ToDegrees(lon2), ToDegrees(lat2));
    }

    private static double ToRadians(double degrees) => degrees * Math.PI / 180;
    private static double ToDegrees(double radians) => radians * 180 / Math.PI;
}

using NetTopologySuite.Geometries;

namespace Trasy.Api.Shared;

public record GeoPoint(double Lat, double Lon)
{
    public static GeoPoint From(Point point) => new(point.Y, point.X);
}

/// <summary>
/// GeoJSON LineString geometry (RFC 7946): coordinates are [longitude, latitude] pairs.
/// Can be passed to MapLibre on the frontend as-is.
/// </summary>
public record GeoJsonLineString(string Type, double[][] Coordinates)
{
    public const string GeoJsonType = "LineString";

    public static GeoJsonLineString From(LineString line) =>
        new(GeoJsonType, line.Coordinates.Select(c => new[] { Math.Round(c.X, 6), Math.Round(c.Y, 6) }).ToArray());

    /// <summary>Validates the geometry and converts it to an NTS LineString; adds errors under <paramref name="field"/>.</summary>
    public LineString? ToLineString(ValidationErrors errors, string field)
    {
        if (!string.Equals(Type, GeoJsonType, StringComparison.OrdinalIgnoreCase))
        {
            errors.Add(field, $"Geometrie musí být typu '{GeoJsonType}'.");
            return null;
        }
        if (Coordinates is not { Length: >= 2 })
        {
            errors.Add(field, "Geometrie musí obsahovat alespoň 2 body.");
            return null;
        }
        if (Coordinates.Any(c => c is not { Length: >= 2 } || !Geo.IsValidLatLon(c[1], c[0])))
        {
            errors.Add(field, "Každý bod geometrie musí být platná dvojice [zeměpisná délka, zeměpisná šířka].");
            return null;
        }
        return Geo.LineString(Coordinates.Select(c => new Coordinate(c[0], c[1])));
    }
}

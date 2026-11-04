namespace Trasy.Web.Models;

/// <summary>Point as returned by the API (docs/openapi.json → GeoPoint).</summary>
public record GeoPoint(double Lat, double Lon);

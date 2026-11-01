namespace Trasy.Web.Models;

/// <summary>What <c>LeafletMap</c> draws: start flag, route lines and POI dots.</summary>
public record MapScene(GeoPoint? Start, IReadOnlyList<MapRoute> Routes, IReadOnlyList<MapPoi> Pois, bool Fit = true);

/// <param name="Coordinates">GeoJSON order: [lon, lat].</param>
public record MapRoute(int Index, double[][] Coordinates, string Color, bool Active);

public record MapPoi(double Lat, double Lon, string Label, bool Chosen);

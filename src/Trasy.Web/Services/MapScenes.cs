using Trasy.Web.Models;

namespace Trasy.Web.Services;

/// <summary>Converts API routes and POIs into what <c>LeafletMap</c> draws.</summary>
public static class MapScenes
{
    public static MapRoute Route(RouteCandidateDto route, int index, bool active) =>
        new(index, route.Geometry.Coordinates ?? [], Format.RouteColor(index), active);

    /// <param name="color">Category colour for POIs of a chosen category (<see cref="PlanState.PreferredColor"/>).</param>
    public static MapPoi Poi(RoutePoiDto poi, bool chosen, string? color = null) =>
        new(poi.Location.Lat, poi.Location.Lon, $"{poi.Name ?? "Bez názvu"} · {PlanState.CategoryLabel(poi.Category)}", chosen, poi.Id, color);
}

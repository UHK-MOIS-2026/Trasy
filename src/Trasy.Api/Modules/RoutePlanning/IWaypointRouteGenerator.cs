using NetTopologySuite.Geometries;
using Trasy.Api.Shared;

namespace Trasy.Api.Modules.RoutePlanning;

public record WaypointRouteRequest(IReadOnlyList<Coordinate> Coordinates, ActivityType Activity);

/// <summary>Routes along real paths through ordered coordinates, including the final return to the start.</summary>
public interface IWaypointRouteGenerator
{
    Task<GeneratedRoute> GenerateThroughAsync(WaypointRouteRequest request, CancellationToken ct);
}

public sealed class UnavailableWaypointRouteGenerator : IWaypointRouteGenerator
{
    public Task<GeneratedRoute> GenerateThroughAsync(WaypointRouteRequest request, CancellationToken ct) =>
        throw new ExternalServiceException("Přepočet přes zastávky vyžaduje nakonfigurovaný routing openrouteservice. Původní trasu můžete použít bez přepočtu.", true);
}

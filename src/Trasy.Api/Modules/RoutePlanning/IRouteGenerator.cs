using NetTopologySuite.Geometries;
using Trasy.Api.Shared;

namespace Trasy.Api.Modules.RoutePlanning;

public record RouteGenerationRequest(Point Start, ActivityType Activity, double TargetDistanceMeters, int Alternatives);

public record GeneratedRoute(LineString Geometry, double DistanceMeters, double DurationSeconds, double? ElevationGainMeters);

/// <summary>
/// Produces round-trip (loop) geometries. The demo uses <see cref="SyntheticLoopRouteGenerator"/>;
/// an openrouteservice implementation (round_trip option) will replace it without changes to callers.
/// </summary>
public interface IRouteGenerator
{
    Task<IReadOnlyList<GeneratedRoute>> GenerateLoopsAsync(RouteGenerationRequest request, CancellationToken ct);
}

/// <summary>
/// Offline stand-in for a routing engine: builds deterministic, slightly irregular loops through the start point.
/// The geometry does not follow real paths, but distances, POI lookups and ranking work exactly like with real data.
/// </summary>
public sealed class SyntheticLoopRouteGenerator : IRouteGenerator
{
    private const int PointsPerLoop = 64;

    public Task<IReadOnlyList<GeneratedRoute>> GenerateLoopsAsync(RouteGenerationRequest request, CancellationToken ct)
    {
        var start = request.Start.Coordinate;
        var baseRadius = request.TargetDistanceMeters / (2 * Math.PI);
        var routes = new List<GeneratedRoute>(request.Alternatives);

        for (var i = 0; i < request.Alternatives; i++)
        {
            // Spread the loops around the start, give each a different "wobble" so lengths and shapes differ.
            var bearing = 20 + 360.0 / request.Alternatives * i;
            var lobes = 2 + i % 3;
            var amplitude = 0.06 + 0.05 * (i % 2);
            var center = Geo.Destination(start, bearing, baseRadius);

            var coordinates = new Coordinate[PointsPerLoop + 1];
            for (var k = 0; k <= PointsPerLoop; k++)
            {
                var t = 2 * Math.PI * k / PointsPerLoop;
                // sin(lobes * t) is 0 at both ends, so the loop starts and ends exactly at the start point.
                var radius = baseRadius * (1 + amplitude * Math.Sin(lobes * t));
                coordinates[k] = Geo.Destination(center, bearing + 180 + t * 180 / Math.PI, radius);
            }
            coordinates[0] = coordinates[^1] = start.Copy();

            var line = Geo.LineString(coordinates);
            var distance = Geo.LengthMeters(line);
            routes.Add(new GeneratedRoute(
                line, distance, ActivitySpeeds.EstimateDurationSeconds(request.Activity, distance), null));
        }

        return Task.FromResult<IReadOnlyList<GeneratedRoute>>(routes);
    }
}

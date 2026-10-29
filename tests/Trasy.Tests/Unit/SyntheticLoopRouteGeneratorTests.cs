using Trasy.Api.Modules.RoutePlanning;
using Trasy.Api.Shared;

namespace Trasy.Tests.Unit;

public class SyntheticLoopRouteGeneratorTests
{
    private readonly SyntheticLoopRouteGenerator _generator = new();

    [Theory]
    [InlineData(ActivityType.Hiking, 5_000)]
    [InlineData(ActivityType.Hiking, 20_000)]
    [InlineData(ActivityType.Cycling, 60_000)]
    public async Task Loops_StartAndEndAtStart_AndAreCloseToTargetLength(ActivityType activity, double target)
    {
        var start = Geo.Point(50.2092, 15.8328);

        var routes = await _generator.GenerateLoopsAsync(new RouteGenerationRequest(start, activity, target, 3), default);

        Assert.Equal(3, routes.Count);
        Assert.All(routes, r =>
        {
            Assert.True(r.Geometry.IsClosed);
            Assert.True(r.Geometry.StartPoint.Coordinate.Equals2D(start.Coordinate));
            Assert.InRange(r.DistanceMeters, target * 0.95, target * 1.10);
            Assert.Equal(ActivitySpeeds.EstimateDurationSeconds(activity, r.DistanceMeters), r.DurationSeconds);
        });
    }

    [Fact]
    public async Task Alternatives_HaveDifferentShapes()
    {
        var routes = await _generator.GenerateLoopsAsync(
            new RouteGenerationRequest(Geo.Point(50.2092, 15.8328), ActivityType.Hiking, 20_000, 3), default);

        Assert.Equal(3, routes.Select(r => Math.Round(r.Geometry.Centroid.X, 4)).Distinct().Count());
    }

    [Fact]
    public async Task Generation_IsDeterministic()
    {
        var request = new RouteGenerationRequest(Geo.Point(50.2092, 15.8328), ActivityType.Cycling, 30_000, 2);

        var first = await _generator.GenerateLoopsAsync(request, default);
        var second = await _generator.GenerateLoopsAsync(request, default);

        Assert.True(first[1].Geometry.EqualsExact(second[1].Geometry));
    }
}

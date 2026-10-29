using Trasy.Api.Modules.Places;
using Trasy.Api.Modules.RoutePlanning;

namespace Trasy.Tests.Unit;

public class RouteRankerTests
{
    [Fact]
    public void ExactLength_WithEnoughPreferredPois_ScoresFull()
    {
        string[] pois = [PoiCategory.Nature, PoiCategory.Viewpoint, PoiCategory.Nature];

        var score = RouteRanker.Score(20_000, 20_000, pois, [PoiCategory.Nature, PoiCategory.Viewpoint]);

        Assert.Equal(100, score);
    }

    [Fact]
    public void LengthOffByMaxDeviation_LosesDistancePart()
    {
        var score = RouteRanker.Score(20_000, 25_000, [], []);

        Assert.Equal(0, score);
    }

    [Fact]
    public void Preferences_OnlyMatchingPoisCount()
    {
        string[] pois = [PoiCategory.Food, PoiCategory.Food, PoiCategory.Food];

        var withPreference = RouteRanker.Score(20_000, 20_000, pois, [PoiCategory.Nature]);
        var withoutPreference = RouteRanker.Score(20_000, 20_000, pois, []);

        Assert.Equal(40, withPreference);
        Assert.True(withoutPreference > withPreference);
    }

    [Fact]
    public void CloserLength_ScoresHigher_WhenPoisAreEqual()
    {
        string[] pois = [PoiCategory.Historic];

        Assert.True(
            RouteRanker.Score(20_000, 20_500, pois, []) > RouteRanker.Score(20_000, 23_000, pois, []));
    }
}

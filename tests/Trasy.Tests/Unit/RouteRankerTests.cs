using System.Collections;
using Trasy.Api.Modules.Places;
using Trasy.Api.Modules.RoutePlanning;

namespace Trasy.Tests.Unit;

public class RouteRankerTests
{
    [Fact]
    public void FewPreferredPois_NoLongerSaturateScore()
    {
        var sparse = RouteRanker.Score(10_000, 10_000, Repeat(PoiCategory.Nature, 3), [PoiCategory.Nature]);
        var richer = RouteRanker.Score(10_000, 10_000, Repeat(PoiCategory.Nature, 12), [PoiCategory.Nature]);

        Assert.InRange(sparse, 41, 99);
        Assert.True(richer > sparse);
    }

    [Fact]
    public void WithoutPreferences_MoreThanFivePoisCanImproveScore()
    {
        var sparse = RouteRanker.Score(10_000, 10_000, Repeat(PoiCategory.Historic, 5), []);
        var richer = RouteRanker.Score(10_000, 10_000, Repeat(PoiCategory.Historic, 30), []);

        Assert.True(richer > sparse);
    }

    [Fact]
    public void BalancedPreferredCategories_OutrankSameCountOfOneCategory()
    {
        string[] preferred = [PoiCategory.Nature, PoiCategory.Viewpoint];
        var concentrated = Repeat(PoiCategory.Nature, 20);
        var balanced = Repeat(PoiCategory.Nature, 10).Concat(Repeat(PoiCategory.Viewpoint, 10));

        Assert.True(RouteRanker.Score(10_000, 10_000, balanced, preferred)
            > RouteRanker.Score(10_000, 10_000, concentrated, preferred));
    }

    [Fact]
    public void WithoutPreferences_FoodFloodDoesNotOutrankDiverseRoute()
    {
        var diverse = PoiCategory.All.SelectMany(category => Repeat(category, 2));

        Assert.True(RouteRanker.Score(10_000, 10_000, diverse, [])
            > RouteRanker.Score(10_000, 10_000, Repeat(PoiCategory.Food, 500), []));
    }

    [Fact]
    public void SameDensityAndCoverage_AtDifferentLengthsScoresEqually()
    {
        Assert.Equal(
            RouteRanker.Score(5_000, 5_000, Repeat(PoiCategory.Nature, 10), [PoiCategory.Nature]),
            RouteRanker.Score(20_000, 20_000, Repeat(PoiCategory.Nature, 40), [PoiCategory.Nature]));
    }

    [Fact]
    public void SamePoiCount_IsMoreUsefulOnShorterRoute()
    {
        Assert.True(
            RouteRanker.Score(5_000, 5_000, Repeat(PoiCategory.Nature, 10), [PoiCategory.Nature])
            > RouteRanker.Score(20_000, 20_000, Repeat(PoiCategory.Nature, 10), [PoiCategory.Nature]));
    }

    [Fact]
    public void Preferences_IgnoreUnrequestedPois()
    {
        var nature = Repeat(PoiCategory.Nature, 4).ToArray();
        Assert.Equal(
            RouteRanker.Score(10_000, 10_000, nature, [PoiCategory.Nature]),
            RouteRanker.Score(10_000, 10_000, nature.Concat(Repeat(PoiCategory.Food, 500)), [PoiCategory.Nature]));
        Assert.Equal(40, RouteRanker.Score(10_000, 10_000, Repeat(PoiCategory.Food, 500), [PoiCategory.Nature]));
    }

    [Fact]
    public void Preferences_AreCaseInsensitiveTrimmedAndDeduplicated()
    {
        Assert.Equal(
            RouteRanker.Score(10_000, 10_000, [PoiCategory.Nature, PoiCategory.Viewpoint], [PoiCategory.Nature, PoiCategory.Viewpoint]),
            RouteRanker.Score(10_000, 10_000, [" NATURE ", "VIEWPOINT"], ["nature", "NATURE", " viewpoint "]));
    }

    [Theory]
    [InlineData(15_000)]
    [InlineData(25_000)]
    [InlineData(40_000)]
    public void LengthOffByAtLeastMaxDeviation_LosesDistancePart(double actual)
    {
        Assert.Equal(0, RouteRanker.Score(20_000, actual, [], []));
    }

    [Fact]
    public void CloserLength_ScoresHigher_WhenPoisAreEqual()
    {
        string[] pois = [PoiCategory.Historic];
        Assert.True(RouteRanker.Score(20_000, 20_500, pois, [])
            > RouteRanker.Score(20_000, 23_000, pois, []));
    }

    [Fact]
    public void MoreMatchingPois_NeverReduceScore()
    {
        var previous = 0d;
        foreach (var count in new[] { 0, 1, 3, 5, 10, 50, 500 })
        {
            var score = RouteRanker.CalculateScore(10_000, 10_000, Repeat(PoiCategory.Nature, count), [PoiCategory.Nature]);
            Assert.InRange(score, previous, 100);
            previous = score;
        }
    }

    [Fact]
    public void UnroundedScores_DistinguishCandidatesWithSameDisplayScore()
    {
        var fifty = Repeat(PoiCategory.Nature, 50).ToArray();
        var fiftyOne = Repeat(PoiCategory.Nature, 51).ToArray();
        Assert.Equal(RouteRanker.Score(10_000, 10_000, fifty, [PoiCategory.Nature]),
            RouteRanker.Score(10_000, 10_000, fiftyOne, [PoiCategory.Nature]));
        Assert.True(RouteRanker.CalculateScore(10_000, 10_000, fiftyOne, [PoiCategory.Nature])
            > RouteRanker.CalculateScore(10_000, 10_000, fifty, [PoiCategory.Nature]));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void NonPositiveOrNonFiniteLengths_AreRejected(double invalid)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => RouteRanker.Score(invalid, 10_000, [], []));
        Assert.Throws<ArgumentOutOfRangeException>(() => RouteRanker.Score(10_000, invalid, [], []));
    }

    [Theory]
    [InlineData(double.Epsilon, double.Epsilon)]
    [InlineData(double.MaxValue, double.MaxValue)]
    [InlineData(double.Epsilon, double.MaxValue)]
    [InlineData(double.MaxValue, double.Epsilon)]
    public void ExtremeFiniteLengths_KeepScoreInRange(double target, double actual)
    {
        var score = RouteRanker.CalculateScore(target, actual, [PoiCategory.Nature], [PoiCategory.Nature]);
        Assert.True(double.IsFinite(score));
        Assert.InRange(score, 0, 100);
    }

    [Fact]
    public void StreamingPoiCategories_AreEnumeratedOnlyOnce()
    {
        var stream = new SingleUseCategories([PoiCategory.Nature, PoiCategory.Viewpoint]);
        Assert.Equal(
            RouteRanker.Score(10_000, 10_000, [PoiCategory.Nature, PoiCategory.Viewpoint], []),
            RouteRanker.Score(10_000, 10_000, stream, []));
    }

    private static IEnumerable<string> Repeat(string category, int count) => Enumerable.Repeat(category, count);

    private sealed class SingleUseCategories(string[] categories) : IEnumerable<string>
    {
        private bool enumerated;
        public IEnumerator<string> GetEnumerator()
        {
            if (enumerated) throw new InvalidOperationException("The POI sequence was enumerated twice.");
            enumerated = true;
            return ((IEnumerable<string>)categories).GetEnumerator();
        }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}

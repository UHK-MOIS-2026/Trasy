namespace Trasy.Api.Modules.RoutePlanning;

/// <summary>
/// Scores a route candidate 0–100: 40 % how close the length is to the target, 60 % how many interesting POIs it passes.
/// With preferences only POIs of the preferred categories count; without them any POI counts.
/// </summary>
public static class RouteRanker
{
    public const double DistanceWeight = 0.4;
    public const double PoiWeight = 0.6;

    /// <summary>Relative length deviation at which the distance part of the score drops to zero.</summary>
    public const double MaxRelativeDeviation = 0.25;

    public const int PoisForFullScoreWithPreferences = 3;
    public const int PoisForFullScoreWithoutPreferences = 5;

    public static int Score(
        double targetMeters,
        double actualMeters,
        IEnumerable<string> poiCategories,
        IReadOnlyCollection<string> preferences)
    {
        var deviation = Math.Abs(actualMeters - targetMeters) / targetMeters;
        var distanceScore = Math.Max(0, 1 - deviation / MaxRelativeDeviation);

        double poiScore;
        if (preferences.Count > 0)
        {
            var preferred = new HashSet<string>(preferences, StringComparer.OrdinalIgnoreCase);
            var matching = poiCategories.Count(preferred.Contains);
            poiScore = Math.Min(1, (double)matching / PoisForFullScoreWithPreferences);
        }
        else
        {
            poiScore = Math.Min(1, (double)poiCategories.Count() / PoisForFullScoreWithoutPreferences);
        }

        return (int)Math.Round(100 * (DistanceWeight * distanceScore + PoiWeight * poiScore));
    }
}

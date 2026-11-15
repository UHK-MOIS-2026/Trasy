using Trasy.Api.Modules.Places;

namespace Trasy.Api.Modules.RoutePlanning;

/// <summary>
/// Scores a candidate 0–100: 40 % length agreement, 60 % category-balanced POI density and coverage.
/// Each relevant category contributes separately, so a flood of one kind of POI cannot replace the others.
/// </summary>
public static class RouteRanker
{
    public const double DistanceWeight = 0.4;
    public const double PoiWeight = 0.6;
    public const double DensityWeight = 0.7;
    public const double CoverageWeight = 0.3;

    /// <summary>Relative length deviation at which the distance part of the score drops to zero.</summary>
    public const double MaxRelativeDeviation = 0.25;

    public static int Score(
        double targetMeters,
        double actualMeters,
        IEnumerable<string> poiCategories,
        IReadOnlyCollection<string> preferences) =>
        (int)Math.Round(CalculateScore(targetMeters, actualMeters, poiCategories, preferences));

    /// <summary>
    /// Unrounded score for ordering candidates before converting the result to the public integer score.
    /// A category's density contribution is d/(1+d), where d is its POI count per actual route kilometre.
    /// Categories absent from the route contribute zero to both density and coverage.
    /// </summary>
    public static double CalculateScore(
        double targetMeters,
        double actualMeters,
        IEnumerable<string> poiCategories,
        IReadOnlyCollection<string> preferences)
    {
        if (!double.IsFinite(targetMeters) || targetMeters <= 0)
            throw new ArgumentOutOfRangeException(nameof(targetMeters), "Target length must be positive and finite.");
        if (!double.IsFinite(actualMeters) || actualMeters <= 0)
            throw new ArgumentOutOfRangeException(nameof(actualMeters), "Actual length must be positive and finite.");
        ArgumentNullException.ThrowIfNull(poiCategories);
        ArgumentNullException.ThrowIfNull(preferences);

        var relevant = new HashSet<string>(preferences.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()),
            StringComparer.OrdinalIgnoreCase);
        if (relevant.Count == 0) relevant.UnionWith(PoiCategory.All);
        var counts = relevant.ToDictionary(category => category, _ => 0d, StringComparer.OrdinalIgnoreCase);
        // Enumerate once: providers may supply a streaming projection rather than a materialized list.
        foreach (var category in poiCategories)
        {
            if (category is not null && counts.TryGetValue(category.Trim(), out var count))
                counts[category.Trim()] = count + 1;
        }

        var deviation = Math.Abs(actualMeters - targetMeters) / targetMeters;
        var distanceScore = Math.Max(0, 1 - deviation / MaxRelativeDeviation);
        var actualKm = actualMeters / 1000;
        // count/(count+km) is equivalent to d/(1+d), without overflowing d for tiny lengths.
        var density = counts.Values.Sum(count => count > 0 ? count / (count + actualKm) : 0) / relevant.Count;
        var coverage = (double)counts.Values.Count(count => count > 0) / relevant.Count;
        var poiScore = DensityWeight * density + CoverageWeight * coverage;
        return Math.Clamp(100 * (DistanceWeight * distanceScore + PoiWeight * poiScore), 0, 100);
    }
}

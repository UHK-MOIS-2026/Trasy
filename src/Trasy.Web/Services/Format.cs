using System.Globalization;
using Trasy.Web.Models;

namespace Trasy.Web.Services;

/// <summary>Czech display texts for routes (numbers, durations, titles, colours).</summary>
public static class Format
{
    // Czech tourist trail colours: red, blue, yellow, green.
    private static readonly string[] RouteColors = ["#c8312b", "#2b5ea7", "#d9a400", "#2f7d4f"];

    public static string RouteColor(int index) => RouteColors[index % RouteColors.Length];

    public static string Letter(int index) => ((char)('A' + index)).ToString();

    public static string Activity(string activityType) => activityType == "Hiking" ? "Pěšky" : "Nepodporovaná aktivita";

    // Decimal comma without relying on the browser's culture data.
    public static string Km(double meters) =>
        (meters / 1000).ToString("0.0", CultureInfo.InvariantCulture).Replace('.', ',') + " km";

    public static string Duration(double seconds)
    {
        var t = TimeSpan.FromSeconds(seconds);
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours} h {t.Minutes} min" : $"{t.Minutes} min";
    }

    /// <summary>
    /// "Okruh – příroda a voda" from the two most common POI categories. When the trip has preferences,
    /// only preferred categories found along the route are used, so the title reflects what the user asked for.
    /// </summary>
    public static string RouteTitle(RouteCandidateDto route, IReadOnlyCollection<string>? preferences = null)
    {
        var groups = (route.Pois ?? []).GroupBy(p => p.Category).ToList();
        if (preferences is { Count: > 0 } && groups.Any(g => g.Key is { } c && preferences.Contains(c)))
            groups = groups.Where(g => g.Key is { } c && preferences.Contains(c)).ToList();
        var top = groups
            .OrderByDescending(g => g.Count())
            .Take(2)
            .Select(g => PlanState.CategoryLabel(g.Key).ToLowerInvariant())
            .ToList();
        return top.Count == 0 ? "Okruh" : "Okruh – " + string.Join(" a ", top);
    }

    /// <summary>
    /// ("Historie", "Historie 4"), ("Kultura", "Kultura 0") – how many places of each chosen category the route offers.
    /// The API lists preferred categories first, so counts are exact unless every listed place is preferred
    /// and more exist beyond the response limit; then they are shown as lower bounds ("50+").
    /// </summary>
    public static IReadOnlyList<(PoiCategory Category, string Text)> PreferenceCounts(RouteCandidateDto route, IReadOnlyCollection<string> preferences)
    {
        var pois = route.Pois ?? [];
        var preferredTotal = pois.Count(p => p.Category is { } c && preferences.Contains(c));
        var truncated = preferredTotal == pois.Count && route.PoiCount > pois.Count;
        return PlanState.Categories
            .Where(c => preferences.Contains(c.Key))
            .Select(c =>
            {
                var count = pois.Count(p => p.Category == c.Key);
                return (c, $"{c.Label} {count}{(truncated && count > 0 ? "+" : "")}");
            })
            .ToList();
    }

    public static string PoiPreview(RouteCandidateDto route)
    {
        var names = (route.Pois ?? [])
            .Select(p => p.Name)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Distinct()
            .Take(3)
            .ToList();
        if (names.Count == 0) return "zatím žádná pojmenovaná místa";
        return string.Join(", ", names) + (route.PoiCount > names.Count ? "…" : "");
    }
}

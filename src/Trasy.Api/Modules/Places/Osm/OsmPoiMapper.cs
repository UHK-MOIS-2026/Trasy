namespace Trasy.Api.Modules.Places.Osm;

/// <summary>
/// Maps OSM tags to our POI categories. Rules are evaluated in order, first match wins.
/// Objects without a name are skipped unless the rule has a fallback name (e.g. unnamed viewpoints).
/// </summary>
public static class OsmPoiMapper
{
    public const int NameMaxLength = 200;

    private sealed record Rule(
        string Key,
        string[] Values,
        string Category,
        string? FallbackName = null,
        (string Key, string Value)? Requires = null);

    // Deliberately excludes very frequent low-value objects (wayside crosses, shrines, small memorials, fast food).
    private static readonly Rule[] Rules =
    [
        new("tourism", ["viewpoint"], PoiCategory.Viewpoint, "Vyhlídka"),
        new("man_made", ["tower"], PoiCategory.Viewpoint, "Rozhledna", ("tower:type", "observation")),
        new("historic", ["castle", "ruins", "fort", "manor", "archaeological_site", "city_gate", "monument", "battlefield", "tower"],
            PoiCategory.Historic),
        new("tourism", ["museum", "gallery", "zoo", "attraction", "theme_park"], PoiCategory.Culture),
        new("natural", ["peak", "cave_entrance", "rock", "stone", "spring", "saddle"], PoiCategory.Nature),
        new("leisure", ["nature_reserve", "park", "garden"], PoiCategory.Nature),
        new("waterway", ["waterfall"], PoiCategory.Water, "Vodopád"),
        new("natural", ["water"], PoiCategory.Water),
        new("amenity", ["restaurant", "cafe", "pub", "biergarten"], PoiCategory.Food),
    ];

    /// <summary>Tag keys a POI candidate must have at least one of; cheap pre-filter before full mapping.</summary>
    public static readonly IReadOnlySet<string> RelevantKeys = Rules.Select(r => r.Key).ToHashSet();

    public static (string Category, string Name)? Map(IReadOnlyDictionary<string, string> tags)
    {
        foreach (var rule in Rules)
        {
            if (!tags.TryGetValue(rule.Key, out var value) || !rule.Values.Contains(value)) continue;
            if (rule.Requires is { } required &&
                (!tags.TryGetValue(required.Key, out var requiredValue) || requiredValue != required.Value)) continue;

            var name = tags.GetValueOrDefault("name:cs") ?? tags.GetValueOrDefault("name") ?? rule.FallbackName;
            if (string.IsNullOrWhiteSpace(name)) return null;

            name = name.Trim();
            return (rule.Category, name.Length > NameMaxLength ? name[..NameMaxLength] : name);
        }
        return null;
    }
}

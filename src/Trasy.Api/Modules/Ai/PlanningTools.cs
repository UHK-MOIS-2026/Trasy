using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Server;
using Trasy.Api.Modules.RoutePlanning;
using Trasy.Api.Shared;

namespace Trasy.Api.Modules.Ai;

/// <summary>The MCP boundary exposes only an anonymous, read-only planning use case.</summary>
public sealed class PlanningTools(RoutePlanningService planning)
{
    public const string GenerateToolName = "generate_routes";

    [McpServerTool(Name = GenerateToolName, ReadOnly = true, Destructive = false)]
    [Description("Vygeneruje a seřadí okružní trasy pro výslovně zadanou aktivitu a vzdálenost. Nic neukládá.")]
    public async Task<string> GenerateRoutes(
        [Description("Zeměpisná šířka startu z formuláře, nikoli odhad z textu.")] double latitude,
        [Description("Zeměpisná délka startu z formuláře, nikoli odhad z textu.")] double longitude,
        [Description("Hiking pro pěší, Cycling pro kolo.")] string activityType,
        [Description("Požadovaná délka v kilometrech, 1 až 200.")] double distanceKm,
        [Description("Kategorie POI: nature, viewpoint, historic, culture, water, food. Bez preferencí prázdné pole.")] string[] preferences,
        [Description("Počet alternativ z formuláře, 1 až 5.")] int alternatives,
        CancellationToken ct)
    {
        var errors = new ValidationErrors();
        if (!Geo.IsValidLatLon(latitude, longitude)) errors.Add("start", "Valid start coordinates are required.");
        if (!Enum.TryParse<ActivityType>(activityType, out var activity) || activityType is not ("Hiking" or "Cycling"))
            errors.Add("activityType", "Use Hiking or Cycling.");
        if (!double.IsFinite(distanceKm) || distanceKm is < 1 or > 200)
            errors.Add("distanceKm", "Must be between 1 and 200 km.");
        if (preferences is null || preferences.Any(p => p is null))
            errors.Add("preferences", "Use an array of category names.");
        errors.ThrowIfAny();
        var result = await planning.GenerateAsync(new(new(latitude, longitude), activity, distanceKm, preferences, alternatives), ct);
        return JsonSerializer.Serialize(result, AiJson.Options);
    }
}

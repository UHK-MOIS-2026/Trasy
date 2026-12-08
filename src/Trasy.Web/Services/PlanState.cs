using Trasy.Web.Models;

namespace Trasy.Web.Services;

public record StartPlace(string Name, GeoPoint Point);
/// <param name="Color">Marks the category when the user chose it: map dots and label chips.
/// Distinct from the UI green and from the trail colours of route lines (red, blue, yellow, green).</param>
public record PoiCategory(string Key, string Label, string Color);

/// <summary>
/// State of the trip wizard shared by its pages: Zadání → Návrhy tras → Co chci vidět → Trasa na mapě.
/// </summary>
public class PlanState
{
    // Keys are the POI categories accepted as GenerateRoutesRequest.preferences (README 6.5).
    public static readonly PoiCategory[] Categories =
    [
        new("nature", "Příroda", "#66a832"), new("water", "Voda", "#1e9bd7"), new("viewpoint", "Vyhlídky", "#8e44ad"),
        new("historic", "Historie", "#a0522d"), new("culture", "Kultura", "#d63384"), new("food", "Občerstvení", "#f57c00"),
    ];

    public string Description { get; set; } = "";
    public string AiCommandDraft { get; set; } = "";
    public string AiCommandDraftContextKey { get; set; } = "";
    public bool UseAi { get; set; } = true;
    public bool UseMapStart { get; set; }
    public int DistanceKm { get; set; } = 10;
    public StartPlace Start { get; private set; } = new("Hradec Králové – centrum", new(50.2092, 15.8328));
    public void SetStart(string name, GeoPoint point) => Start = new(name, point);
    public HashSet<string> Preferences { get; } = ["nature", "water"];

    public bool Submitted { get; private set; }
    public int Revision { get; private set; }
    public bool SubmittedWithAi { get; private set; }
    public bool SubmittedUseMapStart { get; private set; }
    public string SubmittedPrompt { get; private set; } = "";
    public StartPlace PlannedStart { get; private set; } = new("Hradec Králové – centrum", new(50.2092, 15.8328));
    public GenerateRoutesRequest? EffectiveParameters { get; private set; }
    /// <summary>POI categories the current proposals were planned for (from the form or recognised by AI).</summary>
    public IReadOnlyCollection<string> PlannedPreferences => EffectiveParameters?.Preferences ?? [];
    public string? AiMessage { get; private set; }
    public string? Clarification { get; private set; }
    private GenerateRoutesRequest? submittedManualRequest;
    public List<RouteCandidateDto>? Candidates { get; set; }
    public int SelectedIndex { get; private set; }
    public HashSet<Guid> ChosenStops { get; } = [];
    public Guid? SavedRouteId { get; private set; }

    private RouteCandidateDto? recalculatedRoute;
    private IReadOnlyList<Guid> appliedStopIds = Array.Empty<Guid>();
    public RouteCandidateDto? OriginalRoute => Candidates is { } c && SelectedIndex < c.Count ? c[SelectedIndex] : null;
    public RouteCandidateDto? Selected => recalculatedRoute ?? OriginalRoute;
    public IReadOnlyList<Guid> AppliedStopIds => appliedStopIds;
    public bool HasPendingStops => !ChosenStops.SetEquals(appliedStopIds);
    public bool HasRecalculatedRoute => recalculatedRoute is not null;

    public void ApplyRecalculation(RouteCandidateDto route, IReadOnlyList<Guid> orderedStopIds)
    {
        if (OriginalRoute is not { } original || orderedStopIds.Count != ChosenStops.Count || !ChosenStops.SetEquals(orderedStopIds))
            throw new InvalidOperationException("Výsledek neodpovídá zvoleným zastávkám.");
        recalculatedRoute = route with { Rank = original.Rank, Name = original.Name };
        appliedStopIds = orderedStopIds.ToArray();
        SavedRouteId = null;
    }

    public void RestoreOriginalRoute()
    {
        if (recalculatedRoute is not null) SavedRouteId = null;
        recalculatedRoute = null;
        appliedStopIds = Array.Empty<Guid>();
        ChosenStops.Clear();
    }

    public static string CategoryLabel(string? key) => Categories.FirstOrDefault(c => c.Key == key)?.Label ?? "Místo";
    public static string? CategoryColor(string? key) => Categories.FirstOrDefault(c => c.Key == key)?.Color;

    /// <summary>Colour of a POI category the current proposals were planned for; null for the other categories.</summary>
    public string? PreferredColor(string? category) =>
        category is not null && PlannedPreferences.Contains(category) ? CategoryColor(category) : null;

    public void TogglePreference(string key)
    {
        if (!Preferences.Remove(key)) Preferences.Add(key);
    }

    public void Submit()
    {
        if (!UseAi && DistanceKm is < 1 or > 99)
            throw new ArgumentOutOfRangeException(nameof(DistanceKm), "Vzdálenost musí být celé číslo 1 až 99 km.");
        Submitted = true;
        Revision++;
        SubmittedWithAi = UseAi;
        SubmittedUseMapStart = !UseAi || UseMapStart;
        SubmittedPrompt = Description.Trim();
        PlannedStart = Start;
        submittedManualRequest = new(Start.Point, "Hiking", DistanceKm, [.. Preferences], Alternatives: 3);
        ClearResults();
    }

    public void ClearResults()
    {
        Candidates = null;
        EffectiveParameters = null;
        AiMessage = null;
        Clarification = null;
        SelectedIndex = 0;
        RestoreOriginalRoute();
        SavedRouteId = null;
    }

    public void SetResults(GenerateRoutesRequest parameters, List<RouteCandidateDto> candidates, string? message = null, string? resolvedStartName = null)
    {
        if (SubmittedWithAi && !SubmittedUseMapStart)
            PlannedStart = new(resolvedStartName ?? "Start z AI zadání", parameters.Start);
        EffectiveParameters = parameters;
        Candidates = candidates;
        AiMessage = message;
        Clarification = null;
        SelectedIndex = 0;
        RestoreOriginalRoute();
    }

    public void RequestClarification(string message)
    {
        ClearResults();
        Clarification = message;
    }

    public void ResubmitPrompt(string prompt)
    {
        var start = PlannedStart;
        var mapStart = SubmittedUseMapStart;
        Description = prompt;
        UseAi = true;
        UseMapStart = mapStart;
        Submit();
        PlannedStart = start;
    }

    public void SelectRoute(int index)
    {
        if (Candidates is null || index < 0 || index >= Candidates.Count) return;
        if (index != SelectedIndex)
        {
            RestoreOriginalRoute();
            SavedRouteId = null;
        }
        SelectedIndex = index;
    }

    public void MarkSaved(Guid routeId) => SavedRouteId = routeId;

    public bool TryMarkSaved(Guid routeId, int revision, int selectedIndex, RouteCandidateDto expectedRoute)
    {
        if (Revision != revision || SelectedIndex != selectedIndex || !ReferenceEquals(Selected, expectedRoute) || HasPendingStops)
            return false;
        SavedRouteId = routeId;
        return true;
    }

    public void ForgetSavedRoute(Guid routeId)
    {
        if (SavedRouteId == routeId) SavedRouteId = null;
    }

    public GenerateRoutesRequest ToRequest() =>
        submittedManualRequest ?? new(Start.Point, "Hiking", DistanceKm, [.. Preferences], Alternatives: 3);
}

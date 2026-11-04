using Trasy.Web.Models;

namespace Trasy.Web.Services;

public record StartPlace(string Name, GeoPoint Point);
public record Difficulty(string Label, double DistanceKm);
public record PoiCategory(string Key, string Label);
public record TripPreset(string Title, string Description, int StartIndex, int DifficultyIndex, string[] Preferences);

/// <summary>
/// State of the trip wizard shared by its pages: Zadání → Návrhy tras → Co chci vidět → Trasa na mapě.
/// </summary>
public class PlanState
{
    // Start is picked from presets until the API offers place search (README 6.8).
    public static readonly StartPlace[] StartPlaces =
    [
        new("Hradec Králové – centrum", new(50.2092, 15.8328)),
        new("Nový Hradec Králové", new(50.1840, 15.8600)),
        new("Chlum", new(50.2770, 15.7680)),
        new("Třebechovice p. O.", new(50.2010, 15.9920)),
    ];

    public static readonly Difficulty[] Difficulties = [new("lehká", 6), new("střední", 10), new("náročná", 15)];

    // Keys are the POI categories accepted as GenerateRoutesRequest.preferences (README 6.5).
    public static readonly PoiCategory[] Categories =
    [
        new("nature", "Příroda"), new("water", "Voda"), new("viewpoint", "Vyhlídky"),
        new("historic", "Historie"), new("culture", "Kultura"), new("food", "Občerstvení"),
    ];

    public static readonly TripPreset[] Presets =
    [
        new("Lesy a rybníky na půl dne", "Chci pěší okruh dlouhý 10 km. Preferuji přírodu, rybníky a občerstvení.", 1, 1, ["nature", "water", "food"]),
        new("Bojiště 1866 na Chlumu", "Chci pěší okruh dlouhý 10 km. Zajímají mě historická místa a vyhlídky.", 2, 1, ["historic", "viewpoint"]),
        new("Podél Labe a Orlice", "Chci pěší okruh dlouhý 6 km. Preferuji vodu a přírodu.", 0, 0, ["water", "nature"]),
        new("Za kulturou do centra", "Chci pěší okruh dlouhý 6 km. Preferuji kulturu, památky a kavárny.", 0, 0, ["culture", "historic", "food"]),
    ];

    public string Description { get; set; } = "";
    public bool UseAi { get; set; } = true;
    public int StartIndex { get; set; }
    public int DifficultyIndex { get; set; }
    public HashSet<string> Preferences { get; } = ["nature", "water"];

    public bool Submitted { get; private set; }
    public int Revision { get; private set; }
    public bool SubmittedWithAi { get; private set; }
    public string SubmittedPrompt { get; private set; } = "";
    public StartPlace PlannedStart { get; private set; } = StartPlaces[0];
    public GenerateRoutesRequest? EffectiveParameters { get; private set; }
    public string? AiMessage { get; private set; }
    public string? Clarification { get; private set; }
    private GenerateRoutesRequest? submittedManualRequest;
    public List<RouteCandidateDto>? Candidates { get; set; }
    public int SelectedIndex { get; private set; }
    public HashSet<Guid> ChosenStops { get; } = [];

    public StartPlace Start => StartPlaces[StartIndex];
    public Difficulty Difficulty => Difficulties[DifficultyIndex];
    public RouteCandidateDto? Selected => Candidates is { } c && SelectedIndex < c.Count ? c[SelectedIndex] : null;

    public static string CategoryLabel(string? key) => Categories.FirstOrDefault(c => c.Key == key)?.Label ?? "Místo";

    public void TogglePreference(string key)
    {
        if (!Preferences.Remove(key)) Preferences.Add(key);
    }

    public void ApplyPreset(TripPreset preset)
    {
        Description = preset.Description;
        StartIndex = preset.StartIndex;
        DifficultyIndex = preset.DifficultyIndex;
        Preferences.Clear();
        Preferences.UnionWith(preset.Preferences);
    }

    public void Submit()
    {
        Submitted = true;
        Revision++;
        SubmittedWithAi = UseAi;
        SubmittedPrompt = Description.Trim();
        PlannedStart = Start;
        submittedManualRequest = new(Start.Point, "Hiking", Difficulty.DistanceKm, [.. Preferences], Alternatives: 3);
        ClearResults();
    }

    public void ClearResults()
    {
        Candidates = null;
        EffectiveParameters = null;
        AiMessage = null;
        Clarification = null;
        SelectedIndex = 0;
        ChosenStops.Clear();
    }

    public void SetResults(GenerateRoutesRequest parameters, List<RouteCandidateDto> candidates, string? message = null)
    {
        EffectiveParameters = parameters;
        Candidates = candidates;
        AiMessage = message;
        Clarification = null;
        SelectedIndex = 0;
        ChosenStops.Clear();
    }

    public void RequestClarification(string message)
    {
        ClearResults();
        Clarification = message;
    }

    public void ResubmitPrompt(string prompt)
    {
        var start = PlannedStart;
        Description = prompt;
        UseAi = true;
        Submit();
        PlannedStart = start;
    }

    public void SelectRoute(int index)
    {
        if (Candidates is null || index < 0 || index >= Candidates.Count) return;
        if (index != SelectedIndex) ChosenStops.Clear();
        SelectedIndex = index;
    }

    public GenerateRoutesRequest ToRequest() =>
        submittedManualRequest ?? new(Start.Point, "Hiking", Difficulty.DistanceKm, [.. Preferences], Alternatives: 3);
}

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
        new("Lesy a rybníky na půl dne", "Procházka Hradeckými lesy kolem rybníků, na konci kafe.", 1, 1, ["nature", "water", "food"]),
        new("Bojiště 1866 na Chlumu", "Místa bitvy u Hradce Králové a výhled z Chlumu.", 2, 1, ["historic", "viewpoint"]),
        new("Podél Labe a Orlice", "Nenáročně podél řek, vhodné i s kočárkem.", 0, 0, ["water", "nature"]),
        new("Za kulturou do centra", "Krátký okruh centrem s památkami a kavárnou.", 0, 0, ["culture", "historic", "food"]),
    ];

    public string Description { get; set; } = "";
    public int StartIndex { get; set; }
    public int DifficultyIndex { get; set; }
    public HashSet<string> Preferences { get; } = ["nature", "water"];

    public bool Submitted { get; private set; }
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
        Candidates = null;
        SelectedIndex = 0;
        ChosenStops.Clear();
    }

    public void SelectRoute(int index)
    {
        if (index != SelectedIndex) ChosenStops.Clear();
        SelectedIndex = index;
    }

    public GenerateRoutesRequest ToRequest() =>
        new(Start.Point, "Hiking", Difficulty.DistanceKm, [.. Preferences], Alternatives: 3);
}

using Trasy.Web.Models;
using Trasy.Web.Services;

namespace Trasy.Tests.Unit;

public class PlanStateStopsTests
{
    [Fact]
    public void ChoosingStop_LeavesDisplayedRouteUnchanged_UntilConfirmation()
    {
        var state = State(); var original = state.Selected!;
        state.ChosenStops.Add(Guid.NewGuid());
        Assert.True(state.HasPendingStops);
        Assert.Same(original, state.Selected);
        Assert.False(state.TryMarkSaved(Guid.NewGuid(), state.Revision, state.SelectedIndex, original));
    }

    [Fact]
    public void ApplyingRecalculation_UpdatesMetricsGeometryAndOrder_WithoutLosingOriginal()
    {
        var state = State(); var original = state.Selected!;
        var first = Guid.NewGuid(); var second = Guid.NewGuid();
        state.ChosenStops.UnionWith([first, second]);
        state.MarkSaved(Guid.NewGuid());
        var updated = Candidate(15_000);
        state.ApplyRecalculation(updated, [second, first]);
        Assert.Same(original, state.OriginalRoute);
        Assert.Equal(updated.Geometry, state.Selected!.Geometry);
        Assert.Equal(15_000, state.Selected.DistanceMeters);
        Assert.Equal(updated.DurationSeconds, state.Selected.DurationSeconds);
        Assert.Equal(original.Name, state.Selected.Name);
        Assert.Equal(new[] { second, first }, state.AppliedStopIds);
        Assert.True(state.ChosenStops.SetEquals([first, second]));
        Assert.False(state.HasPendingStops);
        Assert.Null(state.SavedRouteId);
    }

    [Fact]
    public void ChangingChoiceAfterApply_RequiresRecalculation_AndCanBeUndone()
    {
        var state = State(); var id = Guid.NewGuid(); state.ChosenStops.Add(id);
        state.ApplyRecalculation(Candidate(12_000), [id]);
        var confirmed = state.Selected;
        var next = Guid.NewGuid(); state.ChosenStops.Add(next);
        Assert.True(state.HasPendingStops);
        Assert.Same(confirmed, state.Selected);
        state.ChosenStops.Remove(next);
        Assert.False(state.HasPendingStops);
    }

    [Fact]
    public void RestoreOriginal_ClearsAppliedStopsAndSavedMarker()
    {
        var state = State(); var original = state.Selected!; var id = Guid.NewGuid();
        state.ChosenStops.Add(id); state.ApplyRecalculation(Candidate(12_000), [id]);
        state.MarkSaved(Guid.NewGuid()); state.RestoreOriginalRoute();
        Assert.Same(original, state.Selected);
        Assert.Empty(state.ChosenStops); Assert.Empty(state.AppliedStopIds);
        Assert.False(state.HasPendingStops); Assert.False(state.HasRecalculatedRoute);
        Assert.Null(state.SavedRouteId);
    }

    [Fact]
    public void SelectingSameCandidatePreservesRecalculation_SelectingAnotherClearsIt()
    {
        var state = State(); var id = Guid.NewGuid(); state.ChosenStops.Add(id);
        state.ApplyRecalculation(Candidate(12_000), [id]); var confirmed = state.Selected;
        state.SelectRoute(0); Assert.Same(confirmed, state.Selected);
        state.SelectRoute(1);
        Assert.Same(state.Candidates![1], state.Selected);
        Assert.Empty(state.ChosenStops); Assert.Empty(state.AppliedStopIds);
        Assert.False(state.HasRecalculatedRoute);
    }

    [Fact]
    public void InconsistentResponse_DoesNotReplaceConfirmedRoute()
    {
        var state = State(); var original = state.Selected; var id = Guid.NewGuid(); state.ChosenStops.Add(id);
        Assert.Throws<InvalidOperationException>(() => state.ApplyRecalculation(Candidate(12_000), [Guid.NewGuid()]));
        Assert.Same(original, state.Selected); Assert.True(state.HasPendingStops);
        Assert.Throws<InvalidOperationException>(() => state.ApplyRecalculation(Candidate(12_000), [id, id]));
        Assert.Same(original, state.Selected);
    }

    [Fact]
    public void LateSaveResponse_CannotMarkRecalculatedOrRestoredGeometryAsSaved()
    {
        var state = State(); var original = state.Selected!; var revision = state.Revision; var index = state.SelectedIndex;
        var id = Guid.NewGuid(); state.ChosenStops.Add(id); state.ApplyRecalculation(Candidate(12_000), [id]);
        Assert.False(state.TryMarkSaved(Guid.NewGuid(), revision, index, original));
        var recalculated = state.Selected!; state.RestoreOriginalRoute();
        Assert.False(state.TryMarkSaved(Guid.NewGuid(), revision, index, recalculated));
        Assert.Null(state.SavedRouteId);
        Assert.True(state.TryMarkSaved(Guid.NewGuid(), revision, index, original));
    }

    [Fact]
    public void NewSubmission_ClearsRecalculation_AndRejectsOldSaveResponse()
    {
        var state = State(); var original = state.Selected!; var revision = state.Revision;
        var id = Guid.NewGuid(); state.ChosenStops.Add(id); state.ApplyRecalculation(Candidate(12_000), [id]);
        state.Submit();
        Assert.Null(state.Selected); Assert.Empty(state.AppliedStopIds); Assert.Empty(state.ChosenStops);
        Assert.False(state.TryMarkSaved(Guid.NewGuid(), revision, 0, original));
    }

    [Fact]
    public void PreferredColor_MarksOnlyCategoriesThePlanWasMadeFor()
    {
        var state = State(); // planned with the form defaults: nature, water
        state.TogglePreference("historic"); // editing the form must not recolour the shown proposals
        Assert.Equal(PlanState.CategoryColor("water"), state.PreferredColor("water"));
        Assert.Equal(PlanState.CategoryColor("nature"), state.PreferredColor("nature"));
        Assert.Null(state.PreferredColor("historic"));
        Assert.Null(state.PreferredColor("food"));
        Assert.Null(state.PreferredColor(null));
        Assert.Equal(PlanState.Categories.Length, PlanState.Categories.Select(c => c.Color.ToLowerInvariant()).Distinct().Count());
    }

    private static PlanState State()
    {
        var state = new PlanState { UseAi = false };
        state.Submit();
        state.SetResults(state.ToRequest(), [Candidate(10_000), Candidate(11_000)]);
        return state;
    }
    private static RouteCandidateDto Candidate(double distance) => new(1, "Okruh", "Hiking", distance, distance / 1.2, 20,
        50, new("LineString", [[15, 50], [15.01, 50.01], [15, 50]]), [], 0);
}

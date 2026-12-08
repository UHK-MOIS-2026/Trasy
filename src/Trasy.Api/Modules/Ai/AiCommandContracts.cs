using Trasy.Api.Modules.Community;
using Trasy.Api.Shared;

namespace Trasy.Api.Modules.Ai;

public record AiCommandContext(int CandidateCount = 0, int? SelectedIndex = null,
    SaveRouteRequest? CurrentRoute = null, Guid? SavedRouteId = null, GeoPoint? Start = null);
public record AiCommandRequest(string Prompt, AiCommandContext Context);
public record AiCommandConfirmRequest(string ConfirmationToken);
public enum AiCommandStatus { Completed, NeedsClarification, RequiresLogin, RequiresConfirmation }
public enum AiCommandAction
{
    SelectRoute, SaveRoute, AddFavorite, RemoveFavorite, RateRoute, RemoveRating,
    RenameRoute, PublishRoute, UnpublishRoute, SearchRoutes, DeleteRoute,
}
public record AiCommandResponse(AiCommandStatus Status, string Message, AiCommandAction? Action = null,
    int? SelectedIndex = null, Guid? SavedRouteId = null, RouteDetailDto? Route = null,
    IReadOnlyList<RouteSummaryDto>? Routes = null, string? ConfirmationToken = null);

// Captured only by the HTTP boundary, never read from request JSON or exposed to the model.
public record AiCommandCaller(Guid? UserId, string? Authorization = null, string? Cookie = null);

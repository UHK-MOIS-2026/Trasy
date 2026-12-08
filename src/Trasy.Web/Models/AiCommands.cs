namespace Trasy.Web.Models;

// AI command contract handed off by the backend; enum values travel as strings in OpenAPI.
public record AiCommandContext(
    int CandidateCount = 0,
    int? SelectedIndex = null,
    SaveRouteRequest? CurrentRoute = null,
    Guid? SavedRouteId = null,
    GeoPoint? Start = null);

public record AiCommandRequest(string Prompt, AiCommandContext Context);
public record AiCommandConfirmationRequest(string ConfirmationToken);

public record AiCommandResponse(
    string? Status,
    string? Message,
    string? Action = null,
    int? SelectedIndex = null,
    Guid? SavedRouteId = null,
    RouteDetailDto? Route = null,
    List<RouteSummaryDto>? Routes = null,
    string? ConfirmationToken = null);

using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using Trasy.Api.Modules.Community;
using Trasy.Api.Shared;

namespace Trasy.Api.Modules.Ai;

/// <summary>
/// MCP use cases share the REST application services. Identity comes only from the authenticated
/// MCP HTTP request, never from a tool argument or the language model.
/// </summary>
public sealed class AiCommandTools(RouteService routes, CommunityService community, IHttpContextAccessor http)
{
    [McpServerTool(Name = "select_route", ReadOnly = true, Destructive = false)]
    [Description("Vybere právě jednu dostupnou variantu trasy podle čísla od 1. Počet variant dodá server.")]
    public string SelectRoute(int routeNumber, int candidateCount)
    {
        if (candidateCount is < 1 or > 20 || routeNumber < 1 || routeNumber > candidateCount)
            ValidationErrors.Throw("routeNumber", "Vyberte číslo některé z dostupných tras.");
        return Serialize(new(AiCommandStatus.Completed, $"Vybral jsem trasu číslo {routeNumber}.",
            AiCommandAction.SelectRoute, SelectedIndex: routeNumber - 1));
    }

    [McpServerTool(Name = "save_route", ReadOnly = false, Destructive = false)]
    [Description("Uloží aktuální skutečnou geometrii jako soukromou trasu přihlášeného uživatele. Geometrii dodá server.")]
    public async Task<string> SaveRoute(string name, SaveRouteRequest route, CancellationToken ct)
    {
        var userId = RequireUser();
        ArgumentNullException.ThrowIfNull(route);
        var errors = new ValidationErrors();
        if (route.Geometry?.Coordinates is { Length: > 20_000 }) errors.Add("geometry", "Trasa obsahuje příliš mnoho bodů.");
        if (route.DistanceMeters is { } distance && !double.IsFinite(distance)) errors.Add("distanceMeters", "Délka trasy musí být konečné číslo.");
        if (route.DurationSeconds is { } duration && !double.IsFinite(duration)) errors.Add("durationSeconds", "Čas trasy musí být konečné číslo.");
        if (route.ElevationGainMeters is { } elevation && (!double.IsFinite(elevation) || elevation < 0)) errors.Add("elevationGainMeters", "Stoupání musí být nezáporné konečné číslo.");
        errors.ThrowIfAny();
        var saved = await routes.SaveAsync(userId, route with { Name = name, IsPublic = false }, ct);
        return Serialize(new(AiCommandStatus.Completed, $"Trasu „{saved.Name}“ jsem uložil jako soukromou.",
            AiCommandAction.SaveRoute, SavedRouteId: saved.Id, Route: saved));
    }

    [McpServerTool(Name = "add_favorite", ReadOnly = false, Destructive = false)]
    [Description("Přidá aktuální uloženou trasu do oblíbených přihlášeného uživatele.")]
    public async Task<string> AddFavorite(Guid routeId, CancellationToken ct)
    {
        var userId = RequireUser();
        await community.AddFavoriteAsync(userId, routeId, ct);
        return await Detail(routeId, userId, AiCommandAction.AddFavorite, "Trasu jsem přidal do oblíbených.", ct);
    }

    [McpServerTool(Name = "remove_favorite", ReadOnly = false, Destructive = false)]
    [Description("Odebere aktuální uloženou trasu z oblíbených přihlášeného uživatele.")]
    public async Task<string> RemoveFavorite(Guid routeId, CancellationToken ct)
    {
        var userId = RequireUser();
        await routes.GetAsync(routeId, userId, ct);
        await community.RemoveFavoriteAsync(userId, routeId, ct);
        return await Detail(routeId, userId, AiCommandAction.RemoveFavorite, "Trasu jsem odebral z oblíbených.", ct);
    }

    [McpServerTool(Name = "rate_route", ReadOnly = false, Destructive = false)]
    [Description("Ohodnotí aktuální cizí veřejnou trasu 1 až 5; opakované hodnocení změní předchozí známku.")]
    public async Task<string> RateRoute(Guid routeId, int value, CancellationToken ct)
    {
        var userId = RequireUser();
        await community.RateAsync(userId, routeId, value, ct);
        return await Detail(routeId, userId, AiCommandAction.RateRoute, $"Trasu jsem ohodnotil {value} z 5.", ct);
    }

    [McpServerTool(Name = "remove_rating", ReadOnly = false, Destructive = false)]
    [Description("Zruší vlastní hodnocení aktuální viditelné trasy.")]
    public async Task<string> RemoveRating(Guid routeId, CancellationToken ct)
    {
        var userId = RequireUser();
        await routes.GetAsync(routeId, userId, ct);
        await community.RemoveRatingAsync(userId, routeId, ct);
        return await Detail(routeId, userId, AiCommandAction.RemoveRating, "Vaše hodnocení trasy jsem zrušil.", ct);
    }

    [McpServerTool(Name = "rename_route", ReadOnly = false, Destructive = false)]
    [Description("Přejmenuje aktuální trasu vlastněnou přihlášeným uživatelem.")]
    public async Task<string> RenameRoute(Guid routeId, string name, CancellationToken ct)
    {
        var updated = await routes.UpdateAsync(routeId, RequireUser(), new(Name: name), ct);
        return Serialize(new(AiCommandStatus.Completed, $"Trasa se nyní jmenuje „{updated.Name}“.",
            AiCommandAction.RenameRoute, SavedRouteId: updated.Id, Route: updated));
    }

    [McpServerTool(Name = "publish_route", ReadOnly = false, Destructive = false)]
    [Description("Zveřejní aktuální trasu vlastněnou přihlášeným uživatelem.")]
    public Task<string> PublishRoute(Guid routeId, CancellationToken ct) => Visibility(routeId, true, ct);

    [McpServerTool(Name = "unpublish_route", ReadOnly = false, Destructive = false)]
    [Description("Zneveřejní aktuální trasu vlastněnou přihlášeným uživatelem.")]
    public Task<string> UnpublishRoute(Guid routeId, CancellationToken ct) => Visibility(routeId, false, ct);

    [McpServerTool(Name = "delete_route", ReadOnly = false, Destructive = true)]
    [Description("Nevratně smaže aktuální vlastní trasu. V aplikaci musí předcházet výslovné potvrzení uživatele.")]
    public async Task<string> DeleteRoute(Guid routeId, CancellationToken ct)
    {
        await routes.DeleteAsync(routeId, RequireUser(), ct);
        return Serialize(new(AiCommandStatus.Completed, "Trasa byla smazána.", AiCommandAction.DeleteRoute, SavedRouteId: routeId));
    }

    [McpServerTool(Name = "search_routes", ReadOnly = true, Destructive = false)]
    [Description("Najde nejvýše 20 veřejných pěších tras v okolí bodu z kontextu, s volitelným filtrem délky.")]
    public async Task<string> SearchRoutes(double latitude, double longitude, double radiusKm,
        double? minLengthKm, double? maxLengthKm, string sort, CancellationToken ct)
    {
        var errors = new ValidationErrors();
        if (!Geo.IsValidLatLon(latitude, longitude)) errors.Add("start", "Vyberte platný střed hledání.");
        if (!double.IsFinite(radiusKm) || radiusKm is <= 0 or > RouteService.MaxSearchRadiusKm)
            errors.Add("radiusKm", "Okolí musí být kladné a nejvýše 100 km.");
        if (minLengthKm is { } min && (!double.IsFinite(min) || min < 0)) errors.Add("minLengthKm", "Dolní mez délky musí být nezáporná.");
        if (maxLengthKm is { } max && (!double.IsFinite(max) || max < 0)) errors.Add("maxLengthKm", "Horní mez délky musí být nezáporná.");
        if (minLengthKm > maxLengthKm) errors.Add("minLengthKm", "Dolní mez délky nesmí překročit horní mez.");
        if (!Enum.TryParse<PublicRouteSort>(sort, out var ordering) || !Enum.IsDefined(ordering) || sort != ordering.ToString())
            errors.Add("sort", "Řazení musí být Rating, Distance nebo Newest.");
        errors.ThrowIfAny();
        var found = await routes.SearchPublicAsync(new(latitude, longitude, radiusKm, ActivityType.Hiking,
            minLengthKm, maxLengthKm, ordering, 20), ct);
        return Serialize(new(AiCommandStatus.Completed, $"Našel jsem {found.Count} veřejných tras.",
            AiCommandAction.SearchRoutes, Routes: found));
    }

    private Guid RequireUser()
    {
        var user = http.HttpContext?.User;
        if (user?.Identity?.IsAuthenticated != true || user.FindUserId() is not { } id)
            throw new McpException("Pro tuto operaci je nutné přihlášení.");
        return id;
    }

    private async Task<string> Visibility(Guid routeId, bool isPublic, CancellationToken ct)
    {
        var updated = await routes.UpdateAsync(routeId, RequireUser(), new(IsPublic: isPublic), ct);
        return Serialize(new(AiCommandStatus.Completed, isPublic ? "Trasu jsem zveřejnil." : "Trasa je nyní soukromá.",
            isPublic ? AiCommandAction.PublishRoute : AiCommandAction.UnpublishRoute, SavedRouteId: updated.Id, Route: updated));
    }

    private async Task<string> Detail(Guid routeId, Guid userId, AiCommandAction action, string message, CancellationToken ct) =>
        Serialize(new(AiCommandStatus.Completed, message, action, SavedRouteId: routeId, Route: await routes.GetAsync(routeId, userId, ct)));

    private static string Serialize(AiCommandResponse response) => JsonSerializer.Serialize(response, AiJson.Options);
}

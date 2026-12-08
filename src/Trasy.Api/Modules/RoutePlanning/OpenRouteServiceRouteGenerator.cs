using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using NetTopologySuite.Geometries;
using Trasy.Api.Shared;

namespace Trasy.Api.Modules.RoutePlanning;

public sealed class OpenRouteServiceOptions
{
    public const string Section = "Routing:OpenRouteService";

    /// <summary>API key from https://openrouteservice.org (keep it in user-secrets / env, never in git).</summary>
    public string? ApiKey { get; set; }

    /// <summary>
    /// HeiGIT moved the API to api.heigit.org/openrouteservice; the old api.openrouteservice.org host
    /// answers 410 Gone since 2026-11-24. Existing API keys work with the new URL.
    /// </summary>
    public string BaseUrl { get; set; } = "https://api.heigit.org/openrouteservice";

    /// <summary>Number of generated waypoints of the loop; more points = rounder loop (ORS allows 2–30).</summary>
    public int Points { get; set; } = 4;
}

/// <summary>
/// Real round trips over OSM paths via openrouteservice "round_trip". Each alternative uses a different seed.
/// Free tier limits: ~2 000 directions requests per day, 40 per minute (one request per alternative).
/// </summary>
public sealed class OpenRouteServiceRouteGenerator(
    HttpClient http, IOptions<OpenRouteServiceOptions> options, ILogger<OpenRouteServiceRouteGenerator>? logger = null)
    : IRouteGenerator, IWaypointRouteGenerator
{
    private const int UnroutablePointErrorCode = 2010;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // round_trip lengths are approximate and usually overshoot (+50 % seen in hilly terrain), so with two or more
    // alternatives the last one deliberately aims below the target: users get one shorter option when ORS allows it.
    public const double ShorterAimFactor = 0.9;
    public const double ShorterMinFactor = 0.75;
    // Shapes (seeds) asked for per round. Start with one request – often enough on flat terrain, so a planning costs
    // the same 3 ORS requests as before – and widen only when ORS misses (free tier: 40 requests per minute).
    public static readonly int[] ShorterRoundSizes = [1, 2, 2];
    private const double MinRequestedMeters = 500;
    // Seeds for the shorter option start here so they never repeat the other alternatives' loops (seeds 0..4).
    private const int ShorterSeedBase = 100;

    public async Task<IReadOnlyList<GeneratedRoute>> GenerateLoopsAsync(RouteGenerationRequest request, CancellationToken ct)
    {
        var target = request.TargetDistanceMeters;
        var tasks = Enumerable.Range(0, request.Alternatives).Select(seed =>
            request.Alternatives >= 2 && seed == request.Alternatives - 1
                ? GenerateShorterLoopAsync(request, seed, ct)
                : GenerateLoopAsync(request, seed, target, ct));
        return await Task.WhenAll(tasks);
    }

    /// <summary>
    /// Looks for a loop between <see cref="ShorterMinFactor"/> and 100 % of the target. ORS round trips change shape
    /// with the requested length, so later rounds ask for several shapes (seeds) at once and correct the requested
    /// length by the median overshoot seen so far. If nothing lands in range, the loop closest to the target is
    /// returned, i.e. a regular option – never a much shorter trip than the user asked for.
    /// </summary>
    private async Task<GeneratedRoute> GenerateShorterLoopAsync(RouteGenerationRequest request, int seed, CancellationToken ct)
    {
        var target = request.TargetDistanceMeters;
        var aim = target * ShorterAimFactor;
        var requested = aim;
        var tried = new List<(GeneratedRoute Route, double Ratio)>();
        var nextSeed = ShorterSeedBase + seed;
        foreach (var size in ShorterRoundSizes)
        {
            var length = requested;
            var seeds = new List<int>(size);
            for (var i = 0; i < size; i++, nextSeed += 10) seeds.Add(nextSeed);
            var routes = await Task.WhenAll(seeds.Select(s => GenerateLoopAsync(request, s, length, ct)));
            tried.AddRange(routes.Select(r => (r, r.DistanceMeters / length)));
            var inRange = tried.Select(t => t.Route)
                .Where(r => r.DistanceMeters >= target * ShorterMinFactor && r.DistanceMeters < target).ToList();
            if (inRange.Count > 0) return inRange.MinBy(r => Math.Abs(r.DistanceMeters - aim))!;

            var ratios = tried.Select(t => t.Ratio).Order().ToList();
            requested = Math.Max(MinRequestedMeters, aim / ratios[ratios.Count / 2]);
        }
        return tried.Select(t => t.Route).MinBy(r => Math.Abs(r.DistanceMeters - target))!;
    }

    private async Task<GeneratedRoute> GenerateLoopAsync(RouteGenerationRequest request, int seed, double lengthMeters, CancellationToken ct)
    {
        var body = new
        {
            coordinates = new[] { new[] { request.Start.X, request.Start.Y } },
            elevation = true,
            instructions = false,
            options = new
            {
                round_trip = new { length = Math.Round(lengthMeters), points = options.Value.Points, seed },
            },
        };

        return await SendRouteAsync(body, request.Activity, "start", ct);
    }

    public Task<GeneratedRoute> GenerateThroughAsync(WaypointRouteRequest request, CancellationToken ct)
    {
        if (request.Coordinates.Count is < 2 or > 50 || request.Coordinates.Any(c => !Geo.IsValidLatLon(c.Y, c.X)))
            throw new ArgumentException("Use 2 to 50 valid ordered coordinates.", nameof(request));
        var body = new
        {
            coordinates = request.Coordinates.Select(c => new[] { c.X, c.Y }).ToArray(),
            radiuses = request.Coordinates.Select(_ => RouteRecalculationService.MaxSnapDistanceMeters).ToArray(),
            elevation = true,
            instructions = false,
        };
        return SendRouteAsync(body, request.Activity, "stopIds", ct);
    }

    private async Task<GeneratedRoute> SendRouteAsync(object body, ActivityType activity, string field, CancellationToken ct)
    {
        try { return await SendRouteCoreAsync(body, activity, field, ct); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        { throw new ExternalServiceException("Routing překročil časový limit. Zkuste přepočet znovu.", true); }
        catch (HttpRequestException)
        { throw new ExternalServiceException("Routing není dostupný. Zkuste přepočet později.", true); }
        catch (JsonException)
        { throw new ExternalServiceException("Routing vrátil neplatnou odpověď."); }
    }

    private async Task<GeneratedRoute> SendRouteCoreAsync(object body, ActivityType activity, string field, CancellationToken ct)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post,
            $"{options.Value.BaseUrl.TrimEnd('/')}/v2/directions/{Profile(activity)}/geojson")
        {
            Content = JsonContent.Create(body),
        };
        message.Headers.TryAddWithoutValidation("Authorization", options.Value.ApiKey);
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/geo+json"));

        using var response = await http.SendAsync(message, ct);
        if (!response.IsSuccessStatusCode)
        {
            await ThrowForErrorAsync(response, field, ct);
        }

        var result = await response.Content.ReadFromJsonAsync<OrsResponse>(Json, ct);
        var feature = result?.Features is [var first, ..] ? first : null;
        if (feature?.Geometry?.Coordinates is not { Length: >= 2 } coordinates ||
            coordinates.Any(c => c is not { Length: >= 2 } || !Geo.IsValidLatLon(c[1], c[0])) ||
            feature.Properties?.Summary is not { } summary ||
            !double.IsFinite(summary.Distance) || summary.Distance <= 0 ||
            !double.IsFinite(summary.Duration) || summary.Duration <= 0 ||
            feature.Properties.Ascent is { } ascent && (!double.IsFinite(ascent) || ascent < 0))
        {
            throw new ExternalServiceException("Služba plánování tras nevrátila žádnou trasu.");
        }

        var line = Geo.LineString(coordinates.Select(c => new Coordinate(c[0], c[1])));
        return new GeneratedRoute(
            line,
            feature.Properties.Summary.Distance,
            feature.Properties.Summary.Duration,
            feature.Properties.Ascent);
    }

    public static string Profile(ActivityType activity) => activity switch
    {
        ActivityType.Hiking => "foot-hiking",
        _ => throw new ArgumentOutOfRangeException(nameof(activity), activity, null),
    };

    private async Task ThrowForErrorAsync(HttpResponseMessage response, string field, CancellationToken ct)
    {
        OrsErrorResponse? error = null;
        try
        {
            error = await response.Content.ReadFromJsonAsync<OrsErrorResponse>(Json, ct);
        }
        catch (JsonException)
        {
            // Non-JSON error body (e.g. from a proxy).
        }

        if (error?.Error?.Code == UnroutablePointErrorCode || field == "stopIds" && error?.Error?.Code == 2009)
        {
            ValidationErrors.Throw(field, field == "start"
                ? "V okolí startu nebyla nalezena žádná pěší cesta. Zvolte jiný start."
                : "Pro některý bod nebyla nalezena dostupná pěší cesta do 100 m. Upravte start nebo výběr zastávek.");
        }

        // The user gets a Czech message; the provider's own detail stays in the log for diagnostics
        // (e.g. the 410 "Deprecated HeiGIT API URL" when api.openrouteservice.org was switched off).
        logger?.LogWarning("openrouteservice returned {StatusCode} {Reason}: code {OrsCode}, {OrsMessage}",
            (int)response.StatusCode, response.ReasonPhrase, error?.Error?.Code, error?.Error?.Message);
        throw new ExternalServiceException(
            response.StatusCode == HttpStatusCode.TooManyRequests
                ? "Služba plánování tras je přetížená (limit požadavků). Zkuste to za chvíli."
                : $"Služba plánování tras vrátila chybu (HTTP {(int)response.StatusCode}). Zkuste to později.",
            isTransient: response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable
                || field == "stopIds" && (int)response.StatusCode >= 500);
    }

    private sealed record OrsResponse(OrsFeature[] Features);
    private sealed record OrsFeature(OrsGeometry Geometry, OrsProperties Properties);
    private sealed record OrsGeometry(double[][] Coordinates);
    private sealed record OrsProperties(OrsSummary Summary, double? Ascent);
    private sealed record OrsSummary(double Distance, double Duration);
    private sealed record OrsErrorResponse([property: JsonPropertyName("error")] OrsError? Error);
    private sealed record OrsError(int Code, string? Message);
}

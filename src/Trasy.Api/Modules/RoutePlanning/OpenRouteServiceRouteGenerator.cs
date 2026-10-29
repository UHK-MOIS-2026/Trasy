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

    public string BaseUrl { get; set; } = "https://api.openrouteservice.org";

    /// <summary>Number of generated waypoints of the loop; more points = rounder loop (ORS allows 2–30).</summary>
    public int Points { get; set; } = 4;
}

/// <summary>
/// Real round trips over OSM paths via openrouteservice "round_trip". Each alternative uses a different seed.
/// Free tier limits: ~2 000 directions requests per day, 40 per minute (one request per alternative).
/// </summary>
public sealed class OpenRouteServiceRouteGenerator(HttpClient http, IOptions<OpenRouteServiceOptions> options)
    : IRouteGenerator
{
    private const int UnroutablePointErrorCode = 2010;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<GeneratedRoute>> GenerateLoopsAsync(RouteGenerationRequest request, CancellationToken ct)
    {
        var tasks = Enumerable.Range(0, request.Alternatives).Select(seed => GenerateLoopAsync(request, seed, ct));
        return await Task.WhenAll(tasks);
    }

    private async Task<GeneratedRoute> GenerateLoopAsync(RouteGenerationRequest request, int seed, CancellationToken ct)
    {
        var body = new
        {
            coordinates = new[] { new[] { request.Start.X, request.Start.Y } },
            elevation = true,
            instructions = false,
            options = new
            {
                round_trip = new { length = Math.Round(request.TargetDistanceMeters), points = options.Value.Points, seed },
            },
        };

        using var message = new HttpRequestMessage(HttpMethod.Post,
            $"{options.Value.BaseUrl.TrimEnd('/')}/v2/directions/{Profile(request.Activity)}/geojson")
        {
            Content = JsonContent.Create(body),
        };
        message.Headers.TryAddWithoutValidation("Authorization", options.Value.ApiKey);
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/geo+json"));

        using var response = await http.SendAsync(message, ct);
        if (!response.IsSuccessStatusCode)
        {
            await ThrowForErrorAsync(response, ct);
        }

        var result = await response.Content.ReadFromJsonAsync<OrsResponse>(Json, ct);
        var feature = result?.Features is [var first, ..] ? first : null;
        if (feature?.Geometry.Coordinates is not { Length: >= 2 } coordinates)
        {
            throw new ExternalServiceException("openrouteservice returned no route.");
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
        ActivityType.Cycling => "cycling-regular",
        _ => throw new ArgumentOutOfRangeException(nameof(activity), activity, null),
    };

    private static async Task ThrowForErrorAsync(HttpResponseMessage response, CancellationToken ct)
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

        if (error?.Error?.Code == UnroutablePointErrorCode)
        {
            ValidationErrors.Throw("start", "No path or road was found near the start point.");
        }

        throw new ExternalServiceException(
            response.StatusCode == HttpStatusCode.TooManyRequests
                ? "openrouteservice rate limit exceeded, try again later."
                : $"openrouteservice failed ({(int)response.StatusCode}): {error?.Error?.Message ?? response.ReasonPhrase}",
            isTransient: response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable);
    }

    private sealed record OrsResponse(OrsFeature[] Features);
    private sealed record OrsFeature(OrsGeometry Geometry, OrsProperties Properties);
    private sealed record OrsGeometry(double[][] Coordinates);
    private sealed record OrsProperties(OrsSummary Summary, double? Ascent);
    private sealed record OrsSummary(double Distance, double Duration);
    private sealed record OrsErrorResponse([property: JsonPropertyName("error")] OrsError? Error);
    private sealed record OrsError(int Code, string? Message);
}

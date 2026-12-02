using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Trasy.Api.Modules.RoutePlanning;
using Trasy.Api.Shared;

namespace Trasy.Tests.Unit;

public class OpenRouteServiceRouteGeneratorTests
{
    private const string RouteJson = """
        {"type":"FeatureCollection","features":[{"type":"Feature",
          "geometry":{"type":"LineString","coordinates":[[15.8328,50.2092,230.1],[15.84,50.21,235.0],[15.8328,50.2092,230.1]]},
          "properties":{"ascent":42.5,"descent":42.5,"summary":{"distance":10234.5,"duration":8188.2}}}]}
        """;

    [Fact]
    public async Task SendsRoundTripRequestPerAlternative_AndParsesResponse()
    {
        var handler = new FakeHandler(_ => Respond(HttpStatusCode.OK, RouteJson));
        var generator = CreateGenerator(handler);

        var routes = await generator.GenerateLoopsAsync(
            new RouteGenerationRequest(Geo.Point(50.2092, 15.8328), ActivityType.Hiking, 10_000, 1), default);

        var route = Assert.Single(routes);
        Assert.Equal(10234.5, route.DistanceMeters);
        Assert.Equal(8188.2, route.DurationSeconds);
        Assert.Equal(42.5, route.ElevationGainMeters);
        Assert.Equal(3, route.Geometry.NumPoints);
        Assert.Equal(Geo.Srid, route.Geometry.SRID);

        var request = Assert.Single(handler.Requests);
        Assert.Equal("https://ors.test/v2/directions/foot-hiking/geojson", request.Uri);
        Assert.Equal("secret-key", request.Authorization);
        using var body = JsonDocument.Parse(request.Body);
        Assert.Equal(10_000, RoundTrip(request).GetProperty("length").GetDouble());
        Assert.Equal(15.8328, body.RootElement.GetProperty("coordinates")[0][0].GetDouble());
    }

    [Fact]
    public async Task LastAlternative_AimsBelowTarget_OthersUseFullTarget()
    {
        // A provider that returns exactly what was asked for.
        var handler = new FakeHandler(request => Respond(HttpStatusCode.OK, RouteWithDistance(RequestedLength(request))));
        var generator = CreateGenerator(handler);

        var routes = await generator.GenerateLoopsAsync(
            new RouteGenerationRequest(Geo.Point(50.2092, 15.8328), ActivityType.Hiking, 10_000, 3), default);

        Assert.Equal([10_000, 10_000, 9_000], routes.Select(r => r.DistanceMeters));
        // Regular alternatives: seeds 0 and 1 at the full target; the shorter one: a single request at 90 % suffices.
        Assert.Equal([10_000, 10_000], ShorterRequests(handler, regular: true));
        Assert.Equal([9_000], ShorterRequests(handler));
    }

    [Fact]
    public async Task ShorterAlternative_CorrectsForProviderOvershoot()
    {
        // Like ORS around Adršpach: loops come back 50 % longer than requested.
        var handler = new FakeHandler(request => Respond(HttpStatusCode.OK, RouteWithDistance(RequestedLength(request) * 1.5)));
        var generator = CreateGenerator(handler);

        var routes = await generator.GenerateLoopsAsync(
            new RouteGenerationRequest(Geo.Point(50.62, 16.11), ActivityType.Hiking, 10_000, 3), default);

        Assert.Equal(15_000, routes[0].DistanceMeters);
        Assert.Equal(15_000, routes[1].DistanceMeters);
        Assert.Equal(9_000, routes[2].DistanceMeters);
        // Round 1 asks for 9 km and gets 13.5 km; round 2 (two shapes) corrects by the overshoot: 9 / 1.5 = 6 km -> 9 km.
        Assert.Equal([6_000, 6_000, 9_000], ShorterRequests(handler));
    }

    [Fact]
    public async Task ShorterAlternative_NeverFallsFarBelowTarget()
    {
        // Like ORS around Adršpach: shorter requests flip from far too long to far too short (4 km for a 10 km trip).
        var handler = new FakeHandler(request => Respond(HttpStatusCode.OK,
            RouteWithDistance(RequestedLength(request) < 8_000 ? 4_000 : 15_000)));
        var generator = CreateGenerator(handler);

        var routes = await generator.GenerateLoopsAsync(
            new RouteGenerationRequest(Geo.Point(50.62, 16.11), ActivityType.Hiking, 10_000, 3), default);

        // Nothing landed in 7.5–10 km, so the option falls back to the loop closest to the requested 10 km.
        Assert.Equal(15_000, routes[2].DistanceMeters);
        Assert.Equal(OpenRouteServiceRouteGenerator.ShorterRoundSizes.Sum(), ShorterRequests(handler).Count);
    }

    [Fact]
    public async Task ShorterAlternative_IsLimitedToItsRounds_WhenProviderIgnoresLength()
    {
        var handler = new FakeHandler(_ => Respond(HttpStatusCode.OK, RouteWithDistance(12_000)));
        var generator = CreateGenerator(handler);

        var routes = await generator.GenerateLoopsAsync(
            new RouteGenerationRequest(Geo.Point(50.2092, 15.8328), ActivityType.Hiking, 10_000, 2), default);

        Assert.Equal([12_000, 12_000], routes.Select(r => r.DistanceMeters));
        Assert.Equal(1 + OpenRouteServiceRouteGenerator.ShorterRoundSizes.Sum(), handler.Requests.Count);
    }

    [Theory]
    [InlineData("https://ors.test/openrouteservice")]
    [InlineData("https://ors.test/openrouteservice/")]
    public async Task BaseUrlWithPathPrefix_KeepsPrefix(string baseUrl)
    {
        // The API lives under a path since HeiGIT moved it to api.heigit.org/openrouteservice.
        var handler = new FakeHandler(_ => Respond(HttpStatusCode.OK, RouteJson));
        var generator = new OpenRouteServiceRouteGenerator(new HttpClient(handler),
            Options.Create(new OpenRouteServiceOptions { ApiKey = "secret-key", BaseUrl = baseUrl }));

        await generator.GenerateLoopsAsync(
            new RouteGenerationRequest(Geo.Point(50.2092, 15.8328), ActivityType.Hiking, 10_000, 1), default);

        Assert.Equal("https://ors.test/openrouteservice/v2/directions/foot-hiking/geojson", Assert.Single(handler.Requests).Uri);
    }

    [Fact]
    public async Task UnroutableStart_IsValidationError()
    {
        var generator = CreateGenerator(new FakeHandler(_ =>
            Respond(HttpStatusCode.NotFound, """{"error":{"code":2010,"message":"Could not find routable point"}}""")));

        await Assert.ThrowsAsync<DomainValidationException>(() => generator.GenerateLoopsAsync(
            new RouteGenerationRequest(Geo.Point(50, 15), ActivityType.Hiking, 10_000, 1), default));
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, true)]
    [InlineData(HttpStatusCode.InternalServerError, false)]
    public async Task ProviderErrors_AreExternalServiceErrors(HttpStatusCode status, bool transient)
    {
        var generator = CreateGenerator(new FakeHandler(_ => Respond(status, "oops")));

        var error = await Assert.ThrowsAsync<ExternalServiceException>(() => generator.GenerateLoopsAsync(
            new RouteGenerationRequest(Geo.Point(50, 15), ActivityType.Hiking, 10_000, 1), default));
        Assert.Equal(transient, error.IsTransient);
    }

    private static OpenRouteServiceRouteGenerator CreateGenerator(FakeHandler handler) => new(
        new HttpClient(handler),
        Options.Create(new OpenRouteServiceOptions { ApiKey = "secret-key", BaseUrl = "https://ors.test/" }));

    private static string RouteWithDistance(double meters) => RouteJson.Replace("10234.5",
        meters.ToString(System.Globalization.CultureInfo.InvariantCulture));

    private static double RequestedLength(HttpRequestMessage request)
    {
        using var body = JsonDocument.Parse(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
        return body.RootElement.GetProperty("options").GetProperty("round_trip").GetProperty("length").GetDouble();
    }

    private static JsonElement RoundTrip(RecordedRequest request) =>
        JsonDocument.Parse(request.Body).RootElement.GetProperty("options").GetProperty("round_trip");

    /// <summary>Requested lengths (sorted) of the shorter option's requests (seed ≥ 100) or of the regular ones.</summary>
    private static List<double> ShorterRequests(FakeHandler handler, bool regular = false) => handler.Requests
        .Where(r => RoundTrip(r).GetProperty("seed").GetInt32() >= 100 != regular)
        .Select(r => RoundTrip(r).GetProperty("length").GetDouble()).Order().ToList();

    private static HttpResponseMessage Respond(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed record RecordedRequest(string Uri, string? Authorization, string Body);

    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<RecordedRequest> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
            lock (Requests)
            {
                Requests.Add(new RecordedRequest(
                    request.RequestUri!.ToString(),
                    request.Headers.TryGetValues("Authorization", out var values) ? values.Single() : null,
                    body));
            }
            return respond(request);
        }
    }
}

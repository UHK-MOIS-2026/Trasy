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
            new RouteGenerationRequest(Geo.Point(50.2092, 15.8328), ActivityType.Hiking, 10_000, 2), default);

        Assert.Equal(2, routes.Count);
        Assert.Equal(10234.5, routes[0].DistanceMeters);
        Assert.Equal(8188.2, routes[0].DurationSeconds);
        Assert.Equal(42.5, routes[0].ElevationGainMeters);
        Assert.Equal(3, routes[0].Geometry.NumPoints);
        Assert.Equal(Geo.Srid, routes[0].Geometry.SRID);

        Assert.Equal(2, handler.Requests.Count);
        var request = handler.Requests[0];
        Assert.Equal("https://ors.test/v2/directions/foot-hiking/geojson", request.Uri);
        Assert.Equal("secret-key", request.Authorization);
        using var body = JsonDocument.Parse(request.Body);
        var roundTrip = body.RootElement.GetProperty("options").GetProperty("round_trip");
        Assert.Equal(10_000, roundTrip.GetProperty("length").GetDouble());
        Assert.Equal(15.8328, body.RootElement.GetProperty("coordinates")[0][0].GetDouble());
        Assert.Equal([0, 1], handler.Requests.Select(r =>
            JsonDocument.Parse(r.Body).RootElement.GetProperty("options").GetProperty("round_trip").GetProperty("seed").GetInt32()).Order());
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

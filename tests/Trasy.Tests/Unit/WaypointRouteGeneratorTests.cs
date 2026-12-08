using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Trasy.Api.Modules.RoutePlanning;
using Trasy.Api.Shared;

namespace Trasy.Tests.Unit;

public class WaypointRouteGeneratorTests
{
    private const string Valid = """{"features":[{"geometry":{"coordinates":[[15,50],[15.01,50.01],[15,50]]},"properties":{"summary":{"distance":3000,"duration":2400},"ascent":32}}]}""";

    [Fact]
    public async Task SendsOrderedWaypointsAndSnapLimits_WithoutRoundTrip()
    {
        string? body = null;
        var generator = Create(new Handler(async request =>
        {
            body = await request.Content!.ReadAsStringAsync();
            Assert.Equal("https://ors.test/v2/directions/foot-hiking/geojson", request.RequestUri!.ToString());
            Assert.Equal("test-key", request.Headers.GetValues("Authorization").Single());
            return Response(HttpStatusCode.OK, Valid);
        }));
        var result = await generator.GenerateThroughAsync(Request(), default);
        Assert.Equal(3000, result.DistanceMeters);
        Assert.Equal(2400, result.DurationSeconds);
        Assert.Equal(32, result.ElevationGainMeters);
        using var json = JsonDocument.Parse(body!);
        Assert.False(json.RootElement.TryGetProperty("options", out _));
        var coordinates = json.RootElement.GetProperty("coordinates");
        Assert.Equal(3, coordinates.GetArrayLength());
        Assert.Equal(15.01, coordinates[1][0].GetDouble());
        Assert.Equal(50.01, coordinates[1][1].GetDouble());
        Assert.All(json.RootElement.GetProperty("radiuses").EnumerateArray(), r => Assert.Equal(100, r.GetDouble()));
    }

    [Fact]
    public async Task UnroutableWaypoint_IsValidationErrorOnStopIds()
    {
        var generator = Create(new Handler(_ => Task.FromResult(Response(HttpStatusCode.NotFound, """{"error":{"code":2010}}"""))));
        var error = await Assert.ThrowsAsync<DomainValidationException>(() => generator.GenerateThroughAsync(Request(), default));
        Assert.Contains("stopIds", error.Errors.Keys);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, true)]
    [InlineData(HttpStatusCode.ServiceUnavailable, true)]
    [InlineData(HttpStatusCode.BadGateway, true)]
    public async Task ProviderStatus_IsMappedToExternalFailure(HttpStatusCode status, bool transient)
    {
        var generator = Create(new Handler(_ => Task.FromResult(Response(status, "unavailable"))));
        var error = await Assert.ThrowsAsync<ExternalServiceException>(() => generator.GenerateThroughAsync(Request(), default));
        Assert.Equal(transient, error.IsTransient);
    }

    [Theory]
    [InlineData("invalid")]
    [InlineData("null")]
    [InlineData("""{"features":[]}""")]
    [InlineData("""{"features":[null]}""")]
    [InlineData("""{"features":[{"geometry":null}]}""")]
    [InlineData("""{"features":[{"geometry":{"coordinates":[[15],[15,50]]}}]}""")]
    [InlineData("""{"features":[{"geometry":{"coordinates":[[15,50],[15,50]]},"properties":{"summary":{"distance":0,"duration":0}}}]}""")]
    public async Task MalformedProviderResponse_IsExternalFailure(string body)
    {
        var generator = Create(new Handler(_ => Task.FromResult(Response(HttpStatusCode.OK, body))));
        await Assert.ThrowsAsync<ExternalServiceException>(() => generator.GenerateThroughAsync(Request(), default));
    }

    [Fact]
    public async Task NetworkAndTimeoutFailures_AreTransient()
    {
        foreach (var error in new Exception[] { new HttpRequestException(), new TaskCanceledException() })
        {
            var generator = Create(new Handler(_ => Task.FromException<HttpResponseMessage>(error)));
            Assert.True((await Assert.ThrowsAsync<ExternalServiceException>(() => generator.GenerateThroughAsync(Request(), default))).IsTransient);
        }
    }

    [Fact]
    public async Task NoConfiguredRouter_DoesNotReturnSyntheticGeometry()
    {
        var generator = new UnavailableWaypointRouteGenerator();
        Assert.True((await Assert.ThrowsAsync<ExternalServiceException>(() => generator.GenerateThroughAsync(Request(), default))).IsTransient);
    }

    private static WaypointRouteRequest Request() => new([new(15, 50), new(15.01, 50.01), new(15, 50)], ActivityType.Hiking);
    private static OpenRouteServiceRouteGenerator Create(HttpMessageHandler handler) => new(new HttpClient(handler),
        Options.Create(new OpenRouteServiceOptions { ApiKey = "test-key", BaseUrl = "https://ors.test" }));
    private static HttpResponseMessage Response(HttpStatusCode status, string body) => new(status)
    { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };
    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> reply) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => reply(request);
    }
}

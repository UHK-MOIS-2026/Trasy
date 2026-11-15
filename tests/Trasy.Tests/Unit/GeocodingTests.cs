using System.Net;
using Microsoft.Extensions.Options;
using Trasy.Api.Modules.Places;
using Trasy.Api.Shared;

namespace Trasy.Tests.Unit;

public class GeocodingTests
{
    [Fact]
    public async Task Search_EncodesAddress_ParsesCoordinates_AndCachesNormalizedQuery()
    {
        var handler = new Handler(_ => new(HttpStatusCode.OK)
        {
            Content = new StringContent("""[{"display_name":"Hradec Králové","lat":"50.2092","lon":"15.8328"}]"""),
        });
        using var provider = Create(handler);
        var result = Assert.Single(await provider.SearchAsync("  Hradec & okolí  ", default));
        Assert.Equal(new PlaceSearchResult("Hradec Králové", 50.2092, 15.8328), result);
        await provider.SearchAsync("hradec & okolí", default);
        Assert.Equal(1, handler.Calls);
        Assert.Contains("q=Hradec%20%26%20okol%C3%AD", handler.Uri);
        Assert.Contains("limit=5", handler.Uri);
        Assert.Equal("Trasy-UHK-RoutePlanner/1.0", handler.UserAgent);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ab")]
    [InlineData("abc\nxyz")]
    public async Task InvalidQuery_DoesNotCallProvider(string? query)
    {
        var handler = new Handler(_ => new(HttpStatusCode.OK));
        using var provider = Create(handler);
        await Assert.ThrowsAsync<DomainValidationException>(() => provider.SearchAsync(query, default));
        await Assert.ThrowsAsync<DomainValidationException>(() => provider.SearchAsync(new string('x', 201), default));
        Assert.Equal(0, handler.Calls);
    }

    [Theory]
    [InlineData("oops")]
    [InlineData("null")]
    [InlineData("[null]")]
    [InlineData("[{\"display_name\":\"X\",\"lat\":\"NaN\",\"lon\":\"15\"}]")]
    [InlineData("[{\"display_name\":\"X\",\"lat\":\"91\",\"lon\":\"15\"}]")]
    public async Task MalformedResponses_AreMappedToExternalErrors(string body)
    {
        using var provider = Create(new Handler(_ => new(HttpStatusCode.OK) { Content = new StringContent(body) }));
        var error = await Assert.ThrowsAsync<ExternalServiceException>(() => provider.SearchAsync("Hradec", default));
        Assert.False(error.IsTransient);
    }

    [Theory]
    [InlineData(429, true)]
    [InlineData(500, true)]
    [InlineData(403, false)]
    public async Task ProviderStatus_IsMapped(int status, bool transient)
    {
        using var provider = Create(new Handler(_ => new((HttpStatusCode)status)));
        var error = await Assert.ThrowsAsync<ExternalServiceException>(() => provider.SearchAsync("Hradec", default));
        Assert.Equal(transient, error.IsTransient);
    }

    [Fact]
    public async Task CallerCancellation_IsPreserved()
    {
        using var provider = Create(new Handler(_ => throw new InvalidOperationException("Should not send")));
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => provider.SearchAsync("Hradec", cts.Token));
    }

    [Fact]
    public async Task NetworkFailure_IsTransient()
    {
        using var provider = Create(new Handler(_ => throw new HttpRequestException("offline")));
        var error = await Assert.ThrowsAsync<ExternalServiceException>(() => provider.SearchAsync("Hradec", default));
        Assert.True(error.IsTransient);
    }

    [Fact]
    public async Task Timeout_IsTransient()
    {
        using var provider = Create(new Handler(_ => throw new TaskCanceledException("provider timeout")));
        var error = await Assert.ThrowsAsync<ExternalServiceException>(() => provider.SearchAsync("Hradec", default));
        Assert.True(error.IsTransient);
    }

    [Fact]
    public async Task ConcurrentUncachedSearch_IsRejectedWithoutCallingProvider()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var http = new HttpClient(new BlockingHandler(entered, release));
        using var provider = new NominatimGeocodingProvider(new Factory(http), Options.Create(new NominatimOptions()));
        var first = provider.SearchAsync("Hradec", default);
        await entered.Task;
        try
        {
            var error = await Assert.ThrowsAsync<ExternalServiceException>(() => provider.SearchAsync("Praha", default));
            Assert.True(error.IsTransient);
        }
        finally { release.SetResult(); }
        Assert.Empty(await first);
    }

    [Fact]
    public async Task DistinctQueries_AreSpacedAtLeastOneSecondApart_AndEmptyResultsAreCached()
    {
        var started = new List<long>();
        var handler = new Handler(_ =>
        {
            started.Add(System.Diagnostics.Stopwatch.GetTimestamp());
            return new(HttpStatusCode.OK) { Content = new StringContent("[]") };
        });
        using var provider = Create(handler);
        Assert.Empty(await provider.SearchAsync("Hradec", default));
        Assert.Empty(await provider.SearchAsync("Hradec", default));
        Assert.Empty(await provider.SearchAsync("Praha", default));
        Assert.Equal(2, handler.Calls);
        Assert.True(System.Diagnostics.Stopwatch.GetElapsedTime(started[0], started[1]) >= TimeSpan.FromMilliseconds(999));
    }

    private static NominatimGeocodingProvider Create(Handler handler) => new(
        new Factory(new HttpClient(handler)), Options.Create(new NominatimOptions { BaseUrl = "https://places.test" }));

    private sealed class Factory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    private sealed class BlockingHandler(TaskCompletionSource entered, TaskCompletionSource release) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            entered.SetResult();
            await release.Task.WaitAsync(cancellationToken);
            return new(HttpStatusCode.OK) { Content = new StringContent("[]") };
        }
    }

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public string? Uri { get; private set; }
        public string? UserAgent { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            Uri = request.RequestUri!.AbsoluteUri;
            UserAgent = request.Headers.UserAgent.ToString();
            return Task.FromResult(respond(request));
        }
    }
}

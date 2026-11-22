using System.Net;
using System.Text.Json;
using Trasy.Api.Modules.Ai;
using Trasy.Api.Shared;

namespace Trasy.Tests.Unit;

public sealed class GroqProviderTests
{
    [Fact]
    public async Task Groq_ConvertsToolArgumentsAndKeepsCredentialsOutOfBody()
    {
        string? sent = null; string? authorization = null;
        var handler = new Handler(async (request, _) =>
        {
            sent = await request.Content!.ReadAsStringAsync();
            authorization = request.Headers.Authorization?.Scheme;
            return new(HttpStatusCode.OK) { Content = new StringContent("{\"choices\":[{\"message\":{\"tool_calls\":[{\"function\":{\"name\":\"select_route\",\"arguments\":\"{\\\"routeNumber\\\":2}\"}}]}}]}") };
        });
        using var result = await AiProvider.SendAsync(new Factory(handler), Options(), new { model = "ollama", think = false, stream = false, messages = Array.Empty<object>(), tools = Array.Empty<object>(), options = new { temperature = 0 } }, default);
        Assert.Equal("Bearer", authorization);
        Assert.DoesNotContain("test-key", sent);
        Assert.DoesNotContain("\"think\"", sent);
        Assert.Contains("qwen/qwen3.8-27b", sent);
        Assert.Equal(2, result.RootElement.GetProperty("message").GetProperty("tool_calls")[0].GetProperty("function").GetProperty("arguments").GetProperty("routeNumber").GetInt32());
    }

    [Fact]
    public async Task Groq_RateLimit_RetriesAtMostOnce()
    {
        var count = 0;
        var handler = new Handler((_, _) => { count++; var r = new HttpResponseMessage(HttpStatusCode.TooManyRequests); r.Headers.RetryAfter = new(TimeSpan.Zero); return Task.FromResult(r); });
        var error = await Assert.ThrowsAsync<ExternalServiceException>(() => AiProvider.SendAsync(new Factory(handler), Options(), new { model = "x" }, default));
        Assert.True(error.IsTransient); Assert.Equal(2, count);
    }

    [Fact]
    public async Task Groq_MalformedResponse_ThrowsJsonException()
    {
        var handler = new Handler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"choices\":[]}") }));
        await Assert.ThrowsAsync<JsonException>(() => AiProvider.SendAsync(new Factory(handler), Options(), new { model = "x" }, default));
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{\"choices\":[null]}")]
    [InlineData("{\"choices\":[[]]}")]
    [InlineData("{\"choices\":[{\"message\":null}]}")]
    [InlineData("{\"choices\":[{\"message\":{},\"finish_reason\":\"length\"}]}")]
    [InlineData("{\"choices\":[{\"message\":{\"tool_calls\":[null]}}]}")]
    public async Task Groq_InvalidShapes_AreRejected(string body)
    {
        var handler = new Handler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) }));
        await Assert.ThrowsAsync<JsonException>(() => AiProvider.SendAsync(new Factory(handler), Options(), new { model = "x" }, default));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task Groq_AuthorizationErrors_AreNotRetried(HttpStatusCode status)
    {
        var count = 0;
        var handler = new Handler((_, _) => { count++; return Task.FromResult(new HttpResponseMessage(status)); });
        var error = await Assert.ThrowsAsync<ExternalServiceException>(() => AiProvider.SendAsync(new Factory(handler), Options(), new { model = "x" }, default));
        Assert.False(error.IsTransient); Assert.Equal(1, count);
    }

    [Fact]
    public async Task Groq_ServerError_RetriesOnceAndReportsUnavailable()
    {
        var count = 0;
        var handler = new Handler((_, _) => { count++; var response = new HttpResponseMessage(HttpStatusCode.ServiceUnavailable); response.Headers.RetryAfter = new(TimeSpan.Zero); return Task.FromResult(response); });
        var error = await Assert.ThrowsAsync<ExternalServiceException>(() => AiProvider.SendAsync(new Factory(handler), Options(), new { model = "x" }, default));
        Assert.True(error.IsTransient); Assert.Equal(2, count);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task Groq_InvalidRequest_IsReportedAsConfigurationError(HttpStatusCode status)
    {
        var count = 0;
        var handler = new Handler((_, _) => { count++; return Task.FromResult(new HttpResponseMessage(status)); });
        var error = await Assert.ThrowsAsync<ExternalServiceException>(() =>
            AiProvider.SendAsync(new Factory(handler), Options(), new { model = "x" }, default));
        Assert.False(error.IsTransient);
        Assert.Contains("nastavení modelu", error.Message);
        Assert.Equal(1, count);
    }

    [Fact]
    public async Task Groq_LongRetryAfter_DoesNotRetry()
    {
        var count = 0;
        var handler = new Handler((_, _) => { count++; var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests); response.Headers.RetryAfter = new(TimeSpan.FromSeconds(60)); return Task.FromResult(response); });
        await Assert.ThrowsAsync<ExternalServiceException>(() => AiProvider.SendAsync(new Factory(handler), Options(), new { model = "x" }, default));
        Assert.Equal(1, count);
    }

    [Fact]
    public async Task Groq_Cancellation_StopsRequest()
    {
        var handler = new Handler(async (_, ct) => { await Task.Delay(Timeout.InfiniteTimeSpan, ct); return new(HttpStatusCode.OK); });
        using var source = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => AiProvider.SendAsync(new Factory(handler), Options(), new { model = "x" }, source.Token));
    }

    private static AiOptions Options() => new() { Provider = "Groq", Groq = new() { ApiKey = "test-key", MaxRetries = 1 } };
    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory { public HttpClient CreateClient(string name) => new(handler, false); }
    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    { protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => send(request, ct); }
}

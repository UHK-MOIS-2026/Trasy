using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using Trasy.Api.Shared;

namespace Trasy.Api.Modules.Ai;

/// <summary>Adapts OpenAI-compatible Groq responses to the existing validated model-message contract.</summary>
public static class AiProvider
{
    public static async Task<JsonDocument> SendAsync(IHttpClientFactory clients, AiOptions options, object payload, CancellationToken ct)
    {
        var groq = string.Equals(options.Provider, "Groq", StringComparison.OrdinalIgnoreCase);
        if (!groq && !string.Equals(options.Provider, "Ollama", StringComparison.OrdinalIgnoreCase))
            throw new ExternalServiceException("Neznámý poskytovatel AI.");

        var body = JsonSerializer.SerializeToNode(payload, AiJson.Options)!.AsObject();
        Uri endpoint;
        string? key = null;
        if (groq)
        {
            key = Environment.GetEnvironmentVariable("GROQ_API_KEY");
            if (string.IsNullOrWhiteSpace(key)) key = options.Groq.ApiKey;
            if (string.IsNullOrWhiteSpace(key)) throw new ExternalServiceException("Chybí API klíč poskytovatele AI.");
            if (!Uri.TryCreate(options.Groq.BaseUrl.TrimEnd('/') + "/", UriKind.Absolute, out var baseUri) || baseUri.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(baseUri.UserInfo))
                throw new ExternalServiceException("Neplatná adresa poskytovatele AI.");
            endpoint = new Uri(baseUri, "chat/completions");
            body["model"] = options.Groq.Model;
            body.Remove("think"); body.Remove("keep_alive"); body.Remove("options");
            body["temperature"] = Math.Clamp(options.Groq.Temperature, 0, 2); body["max_completion_tokens"] = Math.Clamp(options.Groq.MaxOutputTokens, 1, 16384);
            body["parallel_tool_calls"] = false; body["reasoning_effort"] = "none";
        }
        else
            endpoint = new Uri(new Uri(options.Ollama.BaseUrl.TrimEnd('/') + "/"), "api/chat");

        using var client = clients.CreateClient(groq ? "Groq" : "Ollama");
        var attempts = groq ? Math.Clamp(options.Groq.MaxRetries, 0, 2) + 1 : 1;
        for (var attempt = 0; attempt < attempts; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint) { Content = JsonContent.Create(body) };
            if (groq) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode)
            {
                if (groq && attempt + 1 < attempts && (response.StatusCode == HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500))
                {
                    var delay = response.Headers.RetryAfter?.Delta ??
                        (response.Headers.RetryAfter?.Date is { } date ? date - DateTimeOffset.UtcNow : TimeSpan.FromSeconds(1));
                    if (delay < TimeSpan.Zero) delay = TimeSpan.Zero;
                    if (delay <= TimeSpan.FromSeconds(5)) { await Task.Delay(delay, ct); continue; }
                }
                if (groq && response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                    throw new ExternalServiceException("Poskytovatel AI odmítl přístup. Zkontrolujte konfiguraci klíče.");
                if (groq && response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound)
                    throw new ExternalServiceException("Poskytovatel AI odmítl požadavek. Zkontrolujte dostupnost a nastavení modelu.");
                throw new ExternalServiceException(response.StatusCode == HttpStatusCode.TooManyRequests
                    ? "Poskytovatel AI překročil limit požadavků. Zkuste to později."
                    : "Poskytovatel AI není dostupný. Zkuste to později.", true);
            }
            await response.Content.LoadIntoBufferAsync(64 * 1024, ct);
            var raw = await response.Content.ReadAsStringAsync(ct);
            if (!groq) return JsonDocument.Parse(raw);
            using var document = JsonDocument.Parse(raw);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() != 1 ||
                choices[0].ValueKind != JsonValueKind.Object || !choices[0].TryGetProperty("message", out var message) || message.ValueKind != JsonValueKind.Object)
                throw new JsonException("Invalid model response");
            if (choices[0].TryGetProperty("finish_reason", out var reason) && reason.ValueKind == JsonValueKind.String && reason.GetString() is not ("stop" or "tool_calls"))
                throw new JsonException("Incomplete model response");
            var result = JsonNode.Parse(message.GetRawText())!.AsObject();
            if (result["tool_calls"] is JsonArray calls)
                foreach (var call in calls)
                {
                    if (call is not JsonObject callObject || callObject["function"] is not JsonObject function)
                        throw new JsonException("Invalid tool call");
                    if (function["arguments"] is not JsonValue value || !value.TryGetValue<string>(out var args)) throw new JsonException("Invalid tool arguments");
                    function["arguments"] = JsonNode.Parse(args) ?? throw new JsonException("Invalid tool arguments");
                }
            return JsonDocument.Parse(new JsonObject { ["message"] = result }.ToJsonString());
        }
        throw new ExternalServiceException("Poskytovatel AI není dostupný.", true);
    }
}

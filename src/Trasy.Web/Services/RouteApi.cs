using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Trasy.Web.Models;

namespace Trasy.Web.Services;

public sealed class RouteApiException(HttpStatusCode? statusCode, string message) : Exception(message)
{
    public HttpStatusCode? StatusCode { get; } = statusCode;
}

/// <summary>Cookie client shared by saved route and community screens.</summary>
public sealed class RouteApi(IHttpClientFactory clients, AuthStateProvider auth)
{
    public async Task<T> GetAsync<T>(string path, CancellationToken ct = default)
    {
        try
        {
            using var response = await clients.CreateClient("Api").GetAsync(path, ct);
            await CheckAsync(response, ct);
            return await response.Content.ReadFromJsonAsync<T>(cancellationToken: ct)
                ?? throw new RouteApiException(null, "Server vrátil prázdnou odpověď. Zkuste načíst data znovu.");
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or NotSupportedException)
        {
            ct.ThrowIfCancellationRequested();
            throw new RouteApiException(null, "Data se nepodařilo načíst. Zkontrolujte připojení a zkuste to znovu.");
        }
    }

    public async Task SendAsync(HttpMethod method, string path, object? body = null, CancellationToken ct = default)
    {
        try
        {
            using var request = new HttpRequestMessage(method, path);
            if (body is not null) request.Content = JsonContent.Create(body);
            using var response = await clients.CreateClient("Api").SendAsync(request, ct);
            await CheckAsync(response, ct);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            ct.ThrowIfCancellationRequested();
            throw new RouteApiException(null, "Výsledek operace nelze ověřit. Před opakováním načtěte trasu znovu.");
        }
    }

    private async Task CheckAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode) return;
        if (response.StatusCode == HttpStatusCode.Unauthorized) auth.SetAnonymous();
        var fallback = response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "Pro tuto akci se prosím přihlaste.",
            HttpStatusCode.Forbidden => "K této operaci nemáte oprávnění.",
            HttpStatusCode.NotFound => "Trasa neexistuje nebo je soukromá.",
            _ => "Operace se nepodařila. Zkuste to znovu.",
        };
        string? detail = null;
        if (response.StatusCode == HttpStatusCode.BadRequest)
        {
            try
            {
                var problem = await response.Content.ReadFromJsonAsync<ApiProblemDetails>(cancellationToken: ct);
                detail = problem?.Errors is { Count: > 0 }
                    ? string.Join(" ", problem.Errors.Values.SelectMany(v => v)) : problem?.Detail;
            }
            catch (Exception e) when (e is JsonException or NotSupportedException) { }
        }
        throw new RouteApiException(response.StatusCode, detail ?? fallback);
    }
}

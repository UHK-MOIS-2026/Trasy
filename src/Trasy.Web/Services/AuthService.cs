using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Trasy.Web.Models;

namespace Trasy.Web.Services;

public sealed class AuthService(IHttpClientFactory clients, AuthStateProvider authState)
{
    public async Task<AuthResult> LogInAsync(string email, string password, CancellationToken ct = default)
    {
        try
        {
            var response = await clients.CreateClient("Api").PostAsJsonAsync(
                "api/auth/login?useCookies=true", new { email, password }, ct);
            if (response.IsSuccessStatusCode)
            {
                var refreshedState = await authState.RefreshAsync();
                return refreshedState.User.Identity?.IsAuthenticated == true
                    ? AuthResult.Success
                    : AuthResult.Failure("Přihlášení se nepodařilo ověřit. Zkontrolujte nastavení cookies a zkuste to znovu.");
            }

            return response.StatusCode == HttpStatusCode.Unauthorized
                ? AuthResult.Failure("E-mail nebo heslo není správné.")
                : AuthResult.Failure(await ReadErrorAsync(response, "Přihlášení se nepodařilo.", ct));
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException)
        {
            return AuthResult.Failure("Backend není dostupný. Zkontrolujte jeho spuštění a zkuste to znovu.");
        }
    }

    public async Task<AuthResult> RegisterAsync(string email, string password, CancellationToken ct = default)
    {
        try
        {
            var response = await clients.CreateClient("Api").PostAsJsonAsync(
                "api/auth/register", new { email, password }, ct);
            if (!response.IsSuccessStatusCode)
                return AuthResult.Failure(await ReadErrorAsync(response, "Registrace se nepodařila.", ct));
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException)
        {
            return AuthResult.Failure("Backend není dostupný. Zkontrolujte jeho spuštění a zkuste to znovu.");
        }

        return await LogInAsync(email, password, ct);
    }

    public async Task<AuthResult> LogOutAsync(CancellationToken ct = default)
    {
        try
        {
            var response = await clients.CreateClient("Api").PostAsJsonAsync("api/auth/logout", new { }, ct);
            if (response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.Unauthorized)
            {
                authState.SetAnonymous();
                return AuthResult.Success;
            }
            return AuthResult.Failure(await ReadErrorAsync(response, "Odhlášení se nepodařilo.", ct));
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException)
        {
            return AuthResult.Failure("Backend není dostupný. Odhlášení se nepodařilo.");
        }
    }

    private static async Task<string> ReadErrorAsync(HttpResponseMessage response, string fallback, CancellationToken ct)
    {
        try
        {
            var problem = await response.Content.ReadFromJsonAsync<ApiProblemDetails>(cancellationToken: ct);
            // Show every problem at once (e.g. all unmet password rules), not just the first one.
            var messages = problem?.Errors?.Values.SelectMany(m => m).Where(m => !string.IsNullOrWhiteSpace(m)).Distinct().ToList();
            var validation = messages is { Count: > 0 } ? string.Join(" ", messages) : null;
            return validation ?? problem?.Detail ?? problem?.Title ?? fallback;
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            return fallback;
        }
    }
}

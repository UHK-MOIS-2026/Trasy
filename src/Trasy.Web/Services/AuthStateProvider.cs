using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Components.Authorization;
using Trasy.Web.Models;

namespace Trasy.Web.Services;

public sealed class AuthStateProvider(IHttpClientFactory clients) : AuthenticationStateProvider
{
    private static readonly AuthenticationState Anonymous = new(new ClaimsPrincipal(new ClaimsIdentity()));
    private Task<AuthenticationState>? cachedState;

    public override Task<AuthenticationState> GetAuthenticationStateAsync() =>
        cachedState ??= LoadAsync();

    public Task<AuthenticationState> RefreshAsync()
    {
        cachedState = LoadAsync();
        NotifyAuthenticationStateChanged(cachedState);
        return cachedState;
    }

    public void SetAnonymous()
    {
        cachedState = Task.FromResult(Anonymous);
        NotifyAuthenticationStateChanged(cachedState);
    }

    private async Task<AuthenticationState> LoadAsync()
    {
        try
        {
            var response = await clients.CreateClient("Api").GetAsync("api/users/me");
            if (response.StatusCode == HttpStatusCode.Unauthorized) return Anonymous;
            if (!response.IsSuccessStatusCode) return Anonymous;

            var user = await response.Content.ReadFromJsonAsync<CurrentUserDto>();
            if (user is null) return Anonymous;

            var name = string.IsNullOrWhiteSpace(user.DisplayName) ? user.Email : user.DisplayName;
            var identity = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new Claim(ClaimTypes.Name, name),
                new Claim(ClaimTypes.Email, user.Email),
            ], "trasy-cookie");
            return new AuthenticationState(new ClaimsPrincipal(identity));
        }
        catch (Exception exception) when (exception is HttpRequestException
            or OperationCanceledException
            or JsonException
            or NotSupportedException)
        {
            return Anonymous;
        }
    }
}

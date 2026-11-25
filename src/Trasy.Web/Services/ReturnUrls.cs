namespace Trasy.Web.Services;

/// <summary>
/// Return addresses after login/registration (e.g. "mapa?ulozit=true" keeps a planned route and reopens saving).
/// Only app-relative paths are allowed, so a crafted link cannot send the user to another site.
/// </summary>
public static class ReturnUrls
{
    public static string Safe(string? returnUrl) =>
        !string.IsNullOrWhiteSpace(returnUrl)
            && !returnUrl.StartsWith('/')
            && !returnUrl.StartsWith('\\')
            && !returnUrl.Contains(':')
            && !returnUrl.Contains('\\')
            ? returnUrl
            : "";

    /// <summary>Link to another auth page that carries the same return address along.</summary>
    public static string Link(string page, string? returnUrl) =>
        Safe(returnUrl) is { Length: > 0 } safe ? $"{page}?returnUrl={Uri.EscapeDataString(safe)}" : page;
}

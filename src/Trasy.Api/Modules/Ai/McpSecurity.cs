using System.Security.Cryptography;
using System.Text;

namespace Trasy.Api.Modules.Ai;

/// <summary>Optional shared secret for hosts that expose the API and MCP on the same public port.</summary>
public static class McpSecurity
{
    public const string HeaderName = "X-Trasy-Mcp-Secret";

    public static WebApplication UseMcpSharedSecret(this WebApplication app)
    {
        if (!app.Configuration.GetValue<bool>("Security:RequireMcpSecret")) return app;
        var secret = app.Configuration["Security:McpSecret"];
        if (secret is null || secret.Length is < 43 or > 256 ||
            secret.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not '-' and not '_'))
            throw new InvalidOperationException("Security:McpSecret must contain 43–256 base64url characters when MCP protection is enabled.");

        var expected = SHA256.HashData(Encoding.UTF8.GetBytes(secret));
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments("/mcp"))
            {
                var supplied = context.Request.Headers[HeaderName];
                if (supplied.Count != 1 || supplied[0] is not { Length: >= 43 and <= 256 } value ||
                    !CryptographicOperations.FixedTimeEquals(expected, SHA256.HashData(Encoding.UTF8.GetBytes(value))))
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }
            }
            await next(context);
        });
        return app;
    }
}

using ModelContextProtocol.Server;
using ModelContextProtocol.AspNetCore;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Http.Metadata;

namespace Trasy.Api.Modules.Ai;

public static class AiModule
{
    private static AiCommandCaller Caller(HttpContext context) => new(
        Trasy.Api.Shared.ClaimsPrincipalExtensions.FindUserId(context.User),
        context.Request.Headers.Authorization.FirstOrDefault(), context.Request.Headers.Cookie.FirstOrDefault());

    public static IServiceCollection AddAiModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<AiOptions>(configuration.GetSection(AiOptions.Section));
        services.AddHttpClient("AiMcp", c =>
        {
            c.Timeout = Timeout.InfiniteTimeSpan;
            if (configuration.GetValue<bool>("Security:RequireMcpSecret"))
                c.DefaultRequestHeaders.Add(McpSecurity.HeaderName, configuration["Security:McpSecret"]);
        })
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false });
        services.AddHttpClient("Ollama", c => c.Timeout = Timeout.InfiniteTimeSpan);
        services.AddHttpClient("Groq", c => c.Timeout = Timeout.InfiniteTimeSpan)
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false });
        services.AddScoped<AiPlanningService>();
        services.AddScoped<AiCommandService>();
        services.AddHttpContextAccessor();
        services.AddMcpServer().WithHttpTransport(options => options.SessionMode = HttpServerSessionMode.Stateless).WithTools<PlanningTools>().WithTools<AiCommandTools>();
        return services;
    }

    public static IEndpointRouteBuilder MapAiEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/ai/plan", (AiPlanRequest request, AiPlanningService service, CancellationToken ct) =>
                service.PlanAsync(request, ct))
            .WithTags("AI planning")
            .WithSummary("Plan a trip from Czech text using a local LLM and MCP")
            .WithDescription("Hiking only. Prompt up to 2000 characters; distance must be explicit. Hiking activity is automatic. An optional start coordinate from the map is authoritative. If start is null, the model extracts a start place name from the prompt and the server resolves it through geocoding. Missing, unfound or ambiguous places require clarification. Alternative count comes only from the form. NeedsClarification never includes route candidates.");
        app.MapPost("/api/ai/command", (AiCommandRequest request, AiCommandService service, HttpContext context, CancellationToken ct) =>
                service.ExecuteAsync(request, Caller(context), ct))
            .WithTags("AI commands")
            .WithSummary("Apply one contextual route command through validated MCP tools")
            .WithDescription("Selection and public search are anonymous. Writes require the caller's current authentication and target only the supplied route context. The model cannot choose identities, route IDs, geometry or server URLs. Deletion returns an expiring actor-bound confirmation token without deleting.");
        app.MapPost("/api/ai/command/confirm", (AiCommandConfirmRequest request, AiCommandService service, HttpContext context, CancellationToken ct) =>
                service.ConfirmAsync(request, Caller(context), ct))
            .WithTags("AI commands")
            .WithSummary("Confirm deletion with the signed token returned by an AI command")
            .WithDescription("Does not call the model. Confirmation expires after two minutes and belongs to the authenticated caller and exact route.");
        app.MapMcp("/mcp").Add(endpoint =>
        {
            endpoint.Metadata.Add(new DisableCorsAttribute());
            endpoint.Metadata.Add(new ExcludeFromDescriptionAttribute());
        });
        return app;
    }
}

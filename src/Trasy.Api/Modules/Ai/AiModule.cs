using ModelContextProtocol.Server;
using ModelContextProtocol.AspNetCore;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Http.Metadata;

namespace Trasy.Api.Modules.Ai;

public static class AiModule
{
    public static IServiceCollection AddAiModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<AiOptions>(configuration.GetSection(AiOptions.Section));
        services.AddHttpClient("AiMcp", c => c.Timeout = Timeout.InfiniteTimeSpan);
        services.AddHttpClient("Ollama", c => c.Timeout = Timeout.InfiniteTimeSpan);
        services.AddScoped<AiPlanningService>();
        services.AddMcpServer().WithHttpTransport(options => options.SessionMode = HttpServerSessionMode.Stateless).WithTools<PlanningTools>();
        return services;
    }

    public static IEndpointRouteBuilder MapAiEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/ai/plan", (AiPlanRequest request, AiPlanningService service, CancellationToken ct) =>
                service.PlanAsync(request, ct))
            .WithTags("AI planning")
            .WithSummary("Plan a trip from Czech text using a local LLM and MCP")
            .WithDescription("Hiking only. Prompt up to 2000 characters; distance must be explicit. Hiking activity is automatic. Start coordinates and alternative count come only from the form. NeedsClarification never includes route candidates.");
        app.MapMcp("/mcp").Add(endpoint =>
        {
            endpoint.Metadata.Add(new DisableCorsAttribute());
            endpoint.Metadata.Add(new ExcludeFromDescriptionAttribute());
        });
        return app;
    }
}

using Trasy.Api.Modules.RoutePlanning;
using Trasy.Api.Shared;

namespace Trasy.Api.Modules.Ai;

public record AiPlanRequest(string Prompt, GeoPoint? Start = null, int Alternatives = 3);

public enum AiPlanStatus { Ready, NeedsClarification }

public record AiPlanResponse(
    AiPlanStatus Status,
    string Message,
    GenerateRoutesRequest? Parameters,
    IReadOnlyList<RouteCandidateDto> Candidates,
    string? ResolvedStartName = null);

public sealed class AiOptions
{
    public const string Section = "Ai";
    public string McpEndpoint { get; set; } = "http://localhost:5073/mcp";
    public int TimeoutSeconds { get; set; } = 180;
    public OllamaOptions Ollama { get; set; } = new();
}

public sealed class OllamaOptions
{
    public string BaseUrl { get; set; } = "http://localhost:11434";
    public string Model { get; set; } = "qwen3:8b";
}

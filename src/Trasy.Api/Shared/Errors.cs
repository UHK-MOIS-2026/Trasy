namespace Trasy.Api.Shared;

// Application-layer errors. They are HTTP-agnostic so the same services can later be called from MCP tools;
// AppExceptionHandler translates them to ProblemDetails responses.

public sealed class NotFoundException(string message) : Exception(message);

public sealed class ForbiddenException(string message) : Exception(message);

/// <summary>An external provider (routing, geocoding…) failed. Transient = worth retrying later (rate limit, outage).</summary>
public sealed class ExternalServiceException(string message, bool isTransient = false) : Exception(message)
{
    public bool IsTransient { get; } = isTransient;
}

public sealed class DomainValidationException(IDictionary<string, string[]> errors)
    : Exception("One or more validation errors occurred.")
{
    public IDictionary<string, string[]> Errors { get; } = errors;
}

public sealed class ValidationErrors
{
    private readonly Dictionary<string, List<string>> _errors = new(StringComparer.OrdinalIgnoreCase);

    public void Add(string field, string message)
    {
        if (!_errors.TryGetValue(field, out var messages))
        {
            _errors[field] = messages = [];
        }
        messages.Add(message);
    }

    public void ThrowIfAny()
    {
        if (_errors.Count > 0)
        {
            throw new DomainValidationException(_errors.ToDictionary(e => e.Key, e => e.Value.ToArray()));
        }
    }

    public static void Throw(string field, string message)
    {
        var errors = new ValidationErrors();
        errors.Add(field, message);
        errors.ThrowIfAny();
    }
}

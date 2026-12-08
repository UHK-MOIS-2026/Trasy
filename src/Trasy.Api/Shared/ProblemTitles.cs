namespace Trasy.Api.Shared;

/// <summary>
/// Czech ProblemDetails titles. The frontend shows the title when a response has no detail or field errors,
/// so framework-generated problems (401 from status-code pages, Identity validation, 429 …) must not be English.
/// </summary>
public static class ProblemTitles
{
    public static string? For(int? status) => status switch
    {
        StatusCodes.Status400BadRequest => "Zadání obsahuje chyby.",
        StatusCodes.Status401Unauthorized => "Nejste přihlášeni.",
        StatusCodes.Status403Forbidden => "K této akci nemáte oprávnění.",
        StatusCodes.Status404NotFound => "Požadovaná položka nebyla nalezena.",
        StatusCodes.Status405MethodNotAllowed => "Tato operace není podporována.",
        StatusCodes.Status409Conflict => "Údaje mezitím změnil někdo jiný. Zkuste to znovu.",
        StatusCodes.Status413PayloadTooLarge => "Požadavek je příliš velký.",
        StatusCodes.Status415UnsupportedMediaType => "Nepodporovaný formát požadavku.",
        StatusCodes.Status429TooManyRequests => "Příliš mnoho požadavků. Zkuste to prosím za chvíli.",
        StatusCodes.Status500InternalServerError => "Na serveru došlo k neočekávané chybě.",
        StatusCodes.Status502BadGateway => "Externí služba vrátila chybu.",
        StatusCodes.Status503ServiceUnavailable => "Služba je dočasně nedostupná. Zkuste to později.",
        StatusCodes.Status504GatewayTimeout => "Externí služba neodpověděla včas.",
        _ => null,
    };

    public static void UseCzechTitle(ProblemDetailsContext context)
    {
        if (For(context.ProblemDetails.Status ?? context.HttpContext.Response.StatusCode) is { } title)
            context.ProblemDetails.Title = title;
    }
}

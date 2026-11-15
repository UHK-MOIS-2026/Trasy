namespace Trasy.Api.Modules.Places;

public static class PlacesModule
{
    public static IServiceCollection AddPlacesModule(this IServiceCollection services)
    {
        services.AddScoped<IPoiProvider, DatabasePoiProvider>();
        services.AddOptions<NominatimOptions>().BindConfiguration(NominatimOptions.Section);
        services.AddHttpClient(NominatimGeocodingProvider.ClientName, http =>
        {
            http.Timeout = TimeSpan.FromSeconds(10);
            http.MaxResponseContentBufferSize = 256 * 1024;
        });
        services.AddSingleton<IGeocodingProvider, NominatimGeocodingProvider>();
        return services;
    }

    public static IEndpointRouteBuilder MapPlacesEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/places/search", (string? q, IGeocodingProvider provider, CancellationToken ct) =>
                provider.SearchAsync(q, ct))
            .WithTags("Places")
            .WithSummary("Search a start place or address (explicit searches only; no autocomplete)")
            .ProducesValidationProblem()
            .ProducesProblem(502)
            .ProducesProblem(503);
        return app;
    }
}

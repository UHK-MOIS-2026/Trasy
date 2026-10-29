namespace Trasy.Api.Modules.Places;

public static class PlacesModule
{
    public static IServiceCollection AddPlacesModule(this IServiceCollection services) => services
        .AddScoped<IPoiProvider, DatabasePoiProvider>();
}

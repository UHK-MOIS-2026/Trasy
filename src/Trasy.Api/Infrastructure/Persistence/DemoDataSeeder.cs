using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Trasy.Api.Modules.Community;
using Trasy.Api.Modules.Identity;
using Trasy.Api.Modules.Places;
using Trasy.Api.Modules.RoutePlanning;
using Trasy.Api.Shared;

namespace Trasy.Api.Infrastructure.Persistence;

/// <summary>
/// Demo data around Hradec Králové. POI coordinates are approximate and hand-picked (not imported from OSM).
/// Routes are created through <see cref="RouteService"/>, so POIs along them are attached the same way as for real saves.
/// </summary>
public sealed class DemoDataSeeder(
    AppDbContext db,
    UserManager<AppUser> userManager,
    RouteService routeService,
    IRouteGenerator generator,
    ILogger<DemoDataSeeder> logger)
{
    public const string DemoPassword = "Demo123!";
    public const string DemoUserEmail = "demo@trasy.demo";
    public static readonly GeoPoint HradecKraloveCenter = new(50.2092, 15.8328);

    private static readonly (string Key, string Name, string Category, double Lat, double Lon)[] DemoPois =
    [
        ("bila-vez", "Bílá věž", PoiCategory.Viewpoint, 50.2097, 15.8331),
        ("katedrala-sv-ducha", "Katedrála sv. Ducha", PoiCategory.Historic, 50.2092, 15.8322),
        ("muzeum-vychodnich-cech", "Muzeum východních Čech", PoiCategory.Culture, 50.2088, 15.8262),
        ("jiraskovy-sady", "Jiráskovy sady", PoiCategory.Nature, 50.2121, 15.8290),
        ("soutok-labe-orlice", "Soutok Labe a Orlice", PoiCategory.Water, 50.2148, 15.8262),
        ("hucak", "Hučák – vodní elektrárna", PoiCategory.Historic, 50.2068, 15.8382),
        ("na-plachte", "Přírodní rezervace Na Plachtě", PoiCategory.Nature, 50.1960, 15.8720),
        ("stribrny-rybnik", "Stříbrný rybník", PoiCategory.Water, 50.1873, 15.8786),
        ("hvezdarna", "Hvězdárna a planetárium", PoiCategory.Culture, 50.1772, 15.8384),
        ("biricka", "Lesopark Biřička", PoiCategory.Nature, 50.1868, 15.8512),
        ("hradecke-lesy", "Hradecké lesy", PoiCategory.Nature, 50.1650, 15.8850),
        ("rozhledna-chlum", "Rozhledna Chlum", PoiCategory.Viewpoint, 50.2779, 15.7529),
        ("pamatnik-chlum", "Památník bitvy 1866 – Chlum", PoiCategory.Historic, 50.2770, 15.7520),
        ("kavarna-u-labe", "Kavárna U Labe (demo)", PoiCategory.Food, 50.2040, 15.8300),
        ("bistro-novy-hradec", "Bistro Nový Hradec (demo)", PoiCategory.Food, 50.1850, 15.8600),
    ];

    public async Task SeedAsync(CancellationToken ct)
    {
        if (await db.Users.AnyAsync(ct))
        {
            return;
        }
        logger.LogInformation("Seeding demo data");

        db.Pois.AddRange(DemoPois.Select(p => new Poi
        {
            ExternalId = $"demo:{p.Key}",
            Name = p.Name,
            Category = p.Category,
            Location = Geo.Point(p.Lat, p.Lon),
            Metadata = """{"source": "demo", "approximate": true}""",
        }));
        await db.SaveChangesAsync(ct);

        var anna = await CreateUserAsync("anna@trasy.demo", "Anna");
        var petr = await CreateUserAsync("petr@trasy.demo", "Petr");
        var demo = await CreateUserAsync(DemoUserEmail, "Demo");

        var center = HradecKraloveCenter;
        var biricka = new GeoPoint(50.1868, 15.8512);
        var hucak = new GeoPoint(50.2068, 15.8382);

        var okruh = await SeedRouteAsync(anna, "Okruh kolem Hradce", ActivityType.Hiking, center, 22, 0, true);
        var labe = await SeedRouteAsync(petr, "Výlet kolem Labe", ActivityType.Cycling, hucak, 31, 1, true);
        var lesy = await SeedRouteAsync(anna, "Přes Hradecké lesy", ActivityType.Cycling, biricka, 25, 2, true);
        var chlum = await SeedRouteAsync(petr, "Na Chlum a zpět", ActivityType.Cycling, center, 40, 2, true);
        var vecerni = await SeedRouteAsync(petr, "Večerní okruh Novým Hradcem", ActivityType.Hiking, biricka, 12, 0, true);
        await SeedRouteAsync(demo, "Moje procházka centrem", ActivityType.Hiking, center, 6, 1, false);

        db.Ratings.AddRange(
            new Rating { UserId = petr.Id, RouteId = okruh, Value = 4 },
            new Rating { UserId = demo.Id, RouteId = okruh, Value = 5 },
            new Rating { UserId = anna.Id, RouteId = labe, Value = 5 },
            new Rating { UserId = demo.Id, RouteId = labe, Value = 5 },
            new Rating { UserId = petr.Id, RouteId = lesy, Value = 3 },
            new Rating { UserId = anna.Id, RouteId = chlum, Value = 4 },
            new Rating { UserId = anna.Id, RouteId = vecerni, Value = 2 });
        db.Favorites.AddRange(
            new Favorite { UserId = demo.Id, RouteId = labe },
            new Favorite { UserId = anna.Id, RouteId = chlum });
        await db.SaveChangesAsync(ct);
        return;

        async Task<Guid> SeedRouteAsync(
            AppUser owner, string name, ActivityType activity, GeoPoint start, double km, int variant, bool isPublic)
        {
            var candidates = await generator.GenerateLoopsAsync(
                new RouteGenerationRequest(Geo.Point(start.Lat, start.Lon), activity, km * 1000, 3), ct);
            var route = candidates[variant];
            var saved = await routeService.SaveAsync(owner.Id, new SaveRouteRequest(
                name, "Demo route.", activity, GeoJsonLineString.From(route.Geometry),
                route.DistanceMeters, route.DurationSeconds, route.ElevationGainMeters, isPublic), ct);
            return saved.Id;
        }
    }

    private async Task<AppUser> CreateUserAsync(string email, string displayName)
    {
        var user = new AppUser { UserName = email, Email = email, EmailConfirmed = true, DisplayName = displayName };
        var result = await userManager.CreateAsync(user, DemoPassword);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"Failed to seed user {email}: {string.Join("; ", result.Errors.Select(e => e.Description))}");
        }
        return user;
    }
}

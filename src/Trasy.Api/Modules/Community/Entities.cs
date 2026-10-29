using NetTopologySuite.Geometries;
using Trasy.Api.Modules.Identity;
using Trasy.Api.Modules.Places;
using Trasy.Api.Shared;

namespace Trasy.Api.Modules.Community;

/// <summary>A route saved to a user's account (table "routes"). Private routes are visible only to the owner.</summary>
public class SavedRoute
{
    public const int NameMaxLength = 200;
    public const int DescriptionMaxLength = 2000;

    public Guid Id { get; set; }
    public Guid OwnerId { get; set; }
    public AppUser Owner { get; set; } = null!;

    public required string Name { get; set; }
    public string? Description { get; set; }
    public ActivityType ActivityType { get; set; }

    public double DistanceMeters { get; set; }
    public double DurationSeconds { get; set; }
    public double? ElevationGainMeters { get; set; }

    public required LineString Geometry { get; set; }
    public required Point StartLocation { get; set; }

    public bool IsPublic { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public List<RoutePoi> Pois { get; set; } = [];
    public List<Rating> Ratings { get; set; } = [];
    public List<Favorite> Favorites { get; set; } = [];
}

public class RoutePoi
{
    public Guid RouteId { get; set; }
    public SavedRoute Route { get; set; } = null!;
    public Guid PoiId { get; set; }
    public Poi Poi { get; set; } = null!;
    public double DistanceFromRouteMeters { get; set; }
}

public class Favorite
{
    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;
    public Guid RouteId { get; set; }
    public SavedRoute Route { get; set; } = null!;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>One rating per user and route (composite primary key = UNIQUE(UserId, RouteId)).</summary>
public class Rating
{
    public const int MinValue = 1;
    public const int MaxValue = 5;

    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;
    public Guid RouteId { get; set; }
    public SavedRoute Route { get; set; } = null!;
    public int Value { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

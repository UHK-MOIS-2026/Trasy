using Microsoft.EntityFrameworkCore;
using Trasy.Api.Infrastructure.Persistence;
using Trasy.Api.Shared;

namespace Trasy.Api.Modules.Community;

/// <summary>Ratings and favorites.</summary>
public sealed class CommunityService(AppDbContext db)
{
    /// <summary>Creates or updates the user's rating of a public route (one rating per user and route).</summary>
    public async Task RateAsync(Guid userId, Guid routeId, int value, CancellationToken ct)
    {
        if (value is < Rating.MinValue or > Rating.MaxValue)
            ValidationErrors.Throw("value", $"Rating must be between {Rating.MinValue} and {Rating.MaxValue}.");

        var route = await db.Routes.AsNoTracking()
            .Where(r => r.Id == routeId)
            .VisibleTo(userId)
            .Select(r => new { r.OwnerId, r.IsPublic })
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException($"Route {routeId} was not found.");
        if (!route.IsPublic) ValidationErrors.Throw("routeId", "Only public routes can be rated.");
        if (route.OwnerId == userId) ValidationErrors.Throw("routeId", "You cannot rate your own route.");

        var rating = await db.Ratings.FindAsync([userId, routeId], ct);
        if (rating is null)
        {
            db.Ratings.Add(new Rating { UserId = userId, RouteId = routeId, Value = value });
        }
        else
        {
            rating.Value = value;
            rating.UpdatedAt = DateTime.UtcNow;
        }
        await db.SaveChangesAsync(ct);
    }

    public async Task RemoveRatingAsync(Guid userId, Guid routeId, CancellationToken ct) =>
        await db.Ratings.Where(r => r.UserId == userId && r.RouteId == routeId).ExecuteDeleteAsync(ct);

    /// <summary>Adds a visible route to favorites. Idempotent.</summary>
    public async Task AddFavoriteAsync(Guid userId, Guid routeId, CancellationToken ct)
    {
        var visible = await db.Routes.Where(r => r.Id == routeId).VisibleTo(userId).AnyAsync(ct);
        if (!visible) throw new NotFoundException($"Route {routeId} was not found.");

        if (await db.Favorites.AnyAsync(f => f.UserId == userId && f.RouteId == routeId, ct)) return;
        db.Favorites.Add(new Favorite { UserId = userId, RouteId = routeId });
        await db.SaveChangesAsync(ct);
    }

    public async Task RemoveFavoriteAsync(Guid userId, Guid routeId, CancellationToken ct) =>
        await db.Favorites.Where(f => f.UserId == userId && f.RouteId == routeId).ExecuteDeleteAsync(ct);

    /// <summary>Favorites that are still visible (a route made private by its owner disappears from others' lists).</summary>
    public async Task<IReadOnlyList<RouteSummaryDto>> GetFavoritesAsync(Guid userId, CancellationToken ct)
    {
        var rows = await db.Favorites.AsNoTracking()
            .Where(f => f.UserId == userId)
            .OrderByDescending(f => f.CreatedAt)
            .Select(f => f.Route)
            .VisibleTo(userId)
            .ToRows()
            .ToListAsync(ct);
        return rows.Select(r => r.ToDto()).ToList();
    }
}

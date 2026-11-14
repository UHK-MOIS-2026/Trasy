using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Trasy.Api.Modules.Community;
using Trasy.Api.Modules.Identity;
using Trasy.Api.Modules.Places;
using Trasy.Api.Shared;

namespace Trasy.Api.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<SavedRoute> Routes => Set<SavedRoute>();
    public DbSet<Poi> Pois => Set<Poi>();
    public DbSet<RoutePoi> RoutePois => Set<RoutePoi>();
    public DbSet<Favorite> Favorites => Set<Favorite>();
    public DbSet<Rating> Ratings => Set<Rating>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.HasPostgresExtension("postgis");
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}

// All spatial columns are geography(…, 4326) so distances and ST_DWithin are in meters (see README ADR-008).

internal sealed class AppUserConfiguration : IEntityTypeConfiguration<AppUser>
{
    public void Configure(EntityTypeBuilder<AppUser> b)
    {
        b.Property(u => u.DisplayName).HasMaxLength(AppUser.DisplayNameMaxLength);
        b.Property(u => u.CreatedAt).HasDefaultValueSql("now()");
    }
}

internal sealed class SavedRouteConfiguration : IEntityTypeConfiguration<SavedRoute>
{
    public void Configure(EntityTypeBuilder<SavedRoute> b)
    {
        b.ToTable("routes");
        // Keep unsupported historical rows intact, but filter them in SQL before enum conversion/materialization.
        b.HasQueryFilter(r => r.ActivityType == ActivityType.Hiking);
        b.Property(r => r.Name).HasMaxLength(SavedRoute.NameMaxLength);
        b.Property(r => r.Description).HasMaxLength(SavedRoute.DescriptionMaxLength);
        b.Property(r => r.ActivityType).HasConversion<string>().HasMaxLength(20);
        b.Property(r => r.Geometry).HasColumnType("geography(LineString,4326)");
        b.Property(r => r.StartLocation).HasColumnType("geography(Point,4326)");

        b.HasOne(r => r.Owner).WithMany().HasForeignKey(r => r.OwnerId).OnDelete(DeleteBehavior.Cascade);

        b.HasIndex(r => r.StartLocation).HasMethod("gist");
        b.HasIndex(r => r.Geometry).HasMethod("gist");
        b.HasIndex(r => new { r.IsPublic, r.ActivityType });
    }
}

internal sealed class PoiConfiguration : IEntityTypeConfiguration<Poi>
{
    public void Configure(EntityTypeBuilder<Poi> b)
    {
        b.ToTable("pois");
        b.Property(p => p.ExternalId).HasMaxLength(100);
        b.Property(p => p.Name).HasMaxLength(200);
        b.Property(p => p.Category).HasMaxLength(50);
        b.Property(p => p.Location).HasColumnType("geography(Point,4326)");
        b.Property(p => p.Metadata).HasColumnType("jsonb");

        b.HasIndex(p => p.ExternalId).IsUnique();
        b.HasIndex(p => p.Location).HasMethod("gist");
        b.HasIndex(p => p.Category);
    }
}

internal sealed class RoutePoiConfiguration : IEntityTypeConfiguration<RoutePoi>
{
    public void Configure(EntityTypeBuilder<RoutePoi> b)
    {
        b.ToTable("route_pois");
        b.HasQueryFilter(x => x.Route.ActivityType == ActivityType.Hiking);
        b.HasKey(x => new { x.RouteId, x.PoiId });
        b.HasOne(x => x.Route).WithMany(r => r.Pois).HasForeignKey(x => x.RouteId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Poi).WithMany().HasForeignKey(x => x.PoiId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class FavoriteConfiguration : IEntityTypeConfiguration<Favorite>
{
    public void Configure(EntityTypeBuilder<Favorite> b)
    {
        b.ToTable("favorites");
        b.HasQueryFilter(x => x.Route.ActivityType == ActivityType.Hiking);
        b.HasKey(x => new { x.UserId, x.RouteId });
        b.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Route).WithMany(r => r.Favorites).HasForeignKey(x => x.RouteId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class RatingConfiguration : IEntityTypeConfiguration<Rating>
{
    public void Configure(EntityTypeBuilder<Rating> b)
    {
        b.ToTable("ratings", t => t.HasCheckConstraint(
            "ck_ratings_value_range", $"value BETWEEN {Rating.MinValue} AND {Rating.MaxValue}"));
        b.HasQueryFilter(x => x.Route.ActivityType == ActivityType.Hiking);
        b.HasKey(x => new { x.UserId, x.RouteId });
        b.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Route).WithMany(r => r.Ratings).HasForeignKey(x => x.RouteId).OnDelete(DeleteBehavior.Cascade);
    }
}

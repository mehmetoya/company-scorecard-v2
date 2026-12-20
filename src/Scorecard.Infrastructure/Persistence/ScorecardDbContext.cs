using System.Linq.Expressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Domain.Organizations;
using Scorecard.Infrastructure.Identity;

namespace Scorecard.Infrastructure.Persistence;

/// <summary>
/// One database, row-level isolation (ADR 0002). Every <see cref="ITenantOwned"/> entity gets a global
/// filter on <see cref="CurrentTenantId"/>, an instance property read per query (Known trap: never a
/// value captured when the model is built). No tenant → Guid.Empty → the filter matches nothing.
/// Users, refresh tokens and the login throttle are the identity store, not tenant data: only Identity code reads them.
/// </summary>
public sealed class ScorecardDbContext(DbContextOptions<ScorecardDbContext> options, ITenantContext tenant)
    : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>(options)
{
    public Guid CurrentTenantId => tenant.TenantId;

    public DbSet<Organization> Organizations => Set<Organization>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<LoginThrottleEntry> LoginThrottle => Set<LoginThrottleEntry>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        base.OnModelCreating(builder);

        builder.Entity<Organization>(e =>
        {
            e.HasKey(o => o.Id);
            e.Property(o => o.Name).HasMaxLength(200).IsRequired();
            e.Property(o => o.CurrencyCode).HasMaxLength(3).IsRequired();
            e.Property(o => o.TimeZoneId).HasMaxLength(64).IsRequired();
            e.Ignore(o => o.TimeZone);
            e.HasIndex(o => o.TenantId);
        });

        builder.Entity<AppUser>(e =>
        {
            e.Property(u => u.DisplayName).HasMaxLength(200).IsRequired();
            e.HasIndex(u => u.TenantId);
            e.HasIndex(u => u.NormalizedEmail).IsUnique();
        });

        builder.Entity<RefreshToken>(e =>
        {
            e.HasKey(t => t.Id);
            e.Property(t => t.TokenHash).HasMaxLength(64).IsRequired();
            e.HasIndex(t => t.TokenHash).IsUnique();
            e.HasIndex(t => t.FamilyId);
        });

        builder.Entity<LoginThrottleEntry>(e =>
        {
            e.ToTable("login_throttle");
            e.HasKey(t => t.EmailHash);
            e.Property(t => t.EmailHash).HasMaxLength(64);
        });

        foreach (var entityType in builder.Model.GetEntityTypes().Where(t => typeof(ITenantOwned).IsAssignableFrom(t.ClrType)))
        {
            var parameter = Expression.Parameter(entityType.ClrType, "e");
            var tenantId = Expression.Property(parameter, nameof(ITenantOwned.TenantId));
            var current = Expression.Property(Expression.Constant(this), nameof(CurrentTenantId));
            builder.Entity(entityType.ClrType).HasQueryFilter(Expression.Lambda(Expression.Equal(tenantId, current), parameter));
        }
    }
}

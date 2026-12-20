using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Scorecard.Application.Common;
using Scorecard.Domain.Organizations;
using Scorecard.Infrastructure.Identity;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Infrastructure.Seeding;

/// <summary>Development-only demo tenants (spec 0001, R-1). The password comes from configuration, never the repo.</summary>
public static partial class DevSeed
{
    public static readonly Guid BoreasId = Guid.Parse("01940000-0000-7000-8000-00000000b0e5");
    public static readonly Guid KuzeyId = Guid.Parse("01940000-0000-7000-8000-0000000c0e2e");

    public static IReadOnlyList<(Guid TenantId, string Email, string Name, Role Role)> Users { get; } =
    [
        (BoreasId, "selim@boreas.test", "Selim Boreas", Role.Owner),
        (BoreasId, "asli@boreas.test", "Aslı Demir", Role.Sales),
        (BoreasId, "murat@boreas.test", "Murat Kaya", Role.Finance),
        (BoreasId, "deniz@boreas.test", "Deniz Ak", Role.Viewer),
        (KuzeyId, "kerem@kuzey.test", "Kerem Kuzey", Role.Owner),
        (KuzeyId, "elif@kuzey.test", "Elif Şahin", Role.Sales),
        (KuzeyId, "can@kuzey.test", "Can Yıldız", Role.Finance),
        (KuzeyId, "ayse@kuzey.test", "Ayşe Tan", Role.Viewer),
    ];

    public static async Task RunAsync(DbContextOptions<ScorecardDbContext> options, UserManager<AppUser> users, string? password, ILogger logger, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(users);
        if (string.IsNullOrEmpty(password))
        {
            LogNoPassword(logger);
            return;
        }

        Organization[] organizations =
        [
            new(BoreasId, "Boreas Mühendislik A.Ş.", "TRY", 1, "Europe/Istanbul"),
            new(KuzeyId, "Kuzey Enerji A.Ş.", "TRY", 1, "Europe/Istanbul"),
        ];
        foreach (var organization in organizations)
        {
            // Seen through its own tenant only: the seed needs no query-filter bypass (ADR 0002).
            var db = new ScorecardDbContext(options, new SeedTenant(organization.Id));
            await using (db.ConfigureAwait(false))
            {
                if (!await db.Organizations.AnyAsync(cancellationToken).ConfigureAwait(false))
                {
                    db.Organizations.Add(organization);
                    await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                }
            }
        }

        foreach (var (tenantId, email, name, role) in Users)
        {
            if (await users.FindByEmailAsync(email).ConfigureAwait(false) is not null)
            {
                continue;
            }

            var result = await users.CreateAsync(new AppUser { Id = Guid.CreateVersion7(), UserName = email, Email = email, EmailConfirmed = true, TenantId = tenantId, DisplayName = name, Role = role }, password).ConfigureAwait(false);
            if (!result.Succeeded)
            {
                throw new InvalidOperationException("Seed user could not be created: " + string.Join(", ", result.Errors.Select(e => e.Code)));
            }
        }
    }

    private sealed class SeedTenant(Guid tenantId) : ITenantContext
    {
        public bool IsAuthenticated => false;

        public Guid UserId => Guid.Empty;

        public Guid TenantId => tenantId;

        public Role Role => default;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Seed:Password is not set; development seed skipped.")]
    private static partial void LogNoPassword(ILogger logger);
}

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Domain.Customers;
using Scorecard.Domain.Organizations;
using Scorecard.Domain.Quotes;
using Scorecard.Infrastructure.Identity;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Infrastructure.Seeding;

/// <summary>
/// Development-only demo tenants (spec 0001, R-1) with sample customers and quotes (spec 0003).
/// The password comes from configuration, never the repo. Every "already seeded?" check runs in
/// the tenant's own context and names the tenant explicitly, so it never depends on the query
/// filter it is used to test (backlog B-12).
/// </summary>
public static partial class DevSeed
{
    public static readonly Guid BoreasId = Guid.Parse("01940000-0000-7000-8000-00000000b0e5");
    public static readonly Guid KuzeyId = Guid.Parse("01940000-0000-7000-8000-0000000c0e2e");

    public static IReadOnlyList<(Guid TenantId, string Email, string Name, Role Role)> Users { get; } =
    [
        (BoreasId, "selim@boreas.test", "Selim Boreas", Role.Owner),
        (BoreasId, "asli@boreas.test", "Aslı Demir", Role.Sales),
        (BoreasId, "ozan@boreas.test", "Ozan Çelik", Role.Sales),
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
                if (!await db.Organizations.AnyAsync(o => o.Id == organization.Id, cancellationToken).ConfigureAwait(false))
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

        await SeedSalesAsync(options, users, cancellationToken).ConfigureAwait(false);
    }

    private static async Task SeedSalesAsync(DbContextOptions<ScorecardDbContext> options, UserManager<AppUser> users, CancellationToken cancellationToken)
    {
        async Task<Guid> UserId(string email) => (await users.FindByEmailAsync(email).ConfigureAwait(false))!.Id;

        var selim = await UserId("selim@boreas.test").ConfigureAwait(false);
        var asli = await UserId("asli@boreas.test").ConfigureAwait(false);
        var ozan = await UserId("ozan@boreas.test").ConfigureAwait(false);
        var elif = await UserId("elif@kuzey.test").ConfigureAwait(false);

        var boreas = new ScorecardDbContext(options, new SeedTenant(BoreasId));
        await using (boreas.ConfigureAwait(false))
        {
            if (!await boreas.Customers.AnyAsync(c => c.TenantId == BoreasId, cancellationToken).ConfigureAwait(false))
            {
                var vega = new Customer(Guid.CreateVersion7(), BoreasId, "Vega Lojistik", "Ayşe Kara", "ayse@vega.example", "0212 000 00 00", At(11, 1));
                var doruk = new Customer(Guid.CreateVersion7(), BoreasId, "Doruk Gıda", null, null, null, At(11, 1));
                var atlas = new Customer(Guid.CreateVersion7(), BoreasId, "Atlas Tekstil", "Zeynep Ok", null, "0232 000 00 00", At(11, 1));
                boreas.Customers.AddRange(vega, doruk, atlas);

                var depot = Open(BoreasId, 1, vega.Id, "Depo Otomasyon Sistemi", 450_000m, new DateOnly(2027, 1, 15), "60 gün teslim", asli, At(11, 10));
                Ok(depot.Send(At(11, 12), Day(11, 12)));
                Ok(depot.AddRevision(new Money(395_000m), new DateOnly(2027, 1, 15), "Ödeme 3 taksite bölündü", At(11, 28), Day(11, 28)));

                var line = Open(BoreasId, 2, doruk.Id, "Hat Modernizasyonu", 720_000m, new DateOnly(2026, 12, 15), null, selim, At(11, 15));
                Ok(line.Send(At(11, 17), Day(11, 17)));

                var energy = Open(BoreasId, 3, atlas.Id, "Enerji İzleme Yazılımı", 340_000m, new DateOnly(2026, 12, 31), null, asli, At(11, 3));
                Ok(energy.Send(At(11, 4), Day(11, 4)));
                Ok(energy.Lose(LossReason.Price, At(12, 1)));

                var field = Open(BoreasId, 4, vega.Id, "Saha Veri Toplama", 260_000m, new DateOnly(2027, 1, 31), null, ozan, At(12, 18));

                boreas.Quotes.AddRange(depot, line, energy, field);
                boreas.QuoteSequences.Add(new QuoteSequence { TenantId = BoreasId, Year = 2026, Last = 4 });
                await boreas.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        var kuzey = new ScorecardDbContext(options, new SeedTenant(KuzeyId));
        await using (kuzey.ConfigureAwait(false))
        {
            if (!await kuzey.Customers.AnyAsync(c => c.TenantId == KuzeyId, cancellationToken).ConfigureAwait(false))
            {
                // The same title as a Boreas customer: titles are unique per organization only (R-6).
                var vega = new Customer(Guid.CreateVersion7(), KuzeyId, "Vega Lojistik", null, null, null, At(11, 1));
                var meridyen = new Customer(Guid.CreateVersion7(), KuzeyId, "Meridyen Tarım", "Mert Aydın", "mert@meridyen.example", null, At(11, 1));
                kuzey.Customers.AddRange(vega, meridyen);

                var upkeep = Open(KuzeyId, 1, meridyen.Id, "Yıllık Bakım Sözleşmesi", 480_000m, new DateOnly(2027, 1, 15), "Yılda 12 bakım ziyareti", elif, At(12, 13));
                Ok(upkeep.Send(At(12, 14), Day(12, 14)));

                kuzey.Quotes.Add(upkeep);
                kuzey.QuoteSequences.Add(new QuoteSequence { TenantId = KuzeyId, Year = 2026, Last = 1 });
                await kuzey.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static Quote Open(Guid tenantId, int sequence, Guid customerId, string title, decimal amount, DateOnly validUntil, string? note, Guid responsible, DateTimeOffset at)
    {
        var (quote, error) = Quote.Open(Guid.CreateVersion7(at), tenantId, new QuoteNumber(2026, sequence), customerId, title, new Money(amount), validUntil, note, responsible, at, DateOnly.FromDateTime(at.UtcDateTime));
        return error is null ? quote! : throw new InvalidOperationException("Seed quote is invalid: " + error.Code);
    }

    private static void Ok(DomainError? error)
    {
        if (error is not null)
        {
            throw new InvalidOperationException("Seed quote step failed: " + error.Code);
        }
    }

    // Fixed sample dates (09:00 UTC = 12:00 in Istanbul) so the demo pipeline has real ages.
    private static DateTimeOffset At(int month, int day) => new(2026, month, day, 9, 0, 0, TimeSpan.Zero);

    private static DateOnly Day(int month, int day) => new(2026, month, day);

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

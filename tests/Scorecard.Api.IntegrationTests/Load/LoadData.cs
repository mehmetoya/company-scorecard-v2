using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Domain.Customers;
using Scorecard.Domain.Expenses;
using Scorecard.Domain.Jobs;
using Scorecard.Domain.Organizations;
using Scorecard.Domain.Quotes;
using Scorecard.Domain.Targets;
using Scorecard.Infrastructure;
using Scorecard.Infrastructure.Identity;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Api.IntegrationTests.Load;

/// <summary>A user k6 plays. A collector writes only to its own share of the jobs, so two of them never meet in one (no 409).</summary>
/// <param name="Address">The client address k6 sends for this user: one per user, as in real life, or the sign-in limit would refuse them.</param>
internal sealed record LoadUser(Guid Id, Guid TenantId, string Email, Role Role, int? Share, string Address);

/// <summary>A sent, valid quote whose customer link k6 creates and opens.</summary>
internal sealed record LoadPublicQuote(string OwnerEmail, Guid Id, string Number);

/// <summary>What one organization holds, counted in the database.</summary>
internal sealed record LoadVolume(
    int Owners, int Sales, int Finance, int Viewers, int Quotes, int OpenQuotes, int Jobs, int RevenueLines, int LinesDueThisMonth, int Expenses, int MonthTargets);

/// <summary>
/// The v1 volume of spec 0017, R-2, built through the domain's own methods. The random choices have a fixed
/// seed; the dates are relative to the run, because the API in the container has the real clock.
/// </summary>
internal sealed class LoadData
{
    public const int Organizations = 5;
    public const int Collectors = 5;

    private const int QuoteCount = 2000;
    private const int OpenQuoteCount = 200;
    private const int JobCount = 600;
    private const int Installments = 6;
    private const int ExpenseCount = 500;
    private const int MonthlyExpenseCount = 20;
    private const int CustomerCount = 150;
    private const int UsersPerOrganization = 10;

    private static readonly TimeZoneInfo Istanbul = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");
    private static readonly string[] Works = ["Depo otomasyonu", "Hat modernizasyonu", "Enerji izleme", "Yıllık bakım", "Saha veri toplama", "Pano yenileme", "Soğutma sistemi", "Yazılım desteği"];

    private readonly DbContextOptions<ScorecardDbContext> options;
    private readonly DateTimeOffset now;
    private readonly DateOnly today;
    private readonly Period month;
    private readonly List<LoadUser> users = [];
    private readonly List<LoadPublicQuote> publicQuotes = [];

    public LoadData(string connectionString, DateTimeOffset now)
    {
        options = new DbContextOptionsBuilder<ScorecardDbContext>().UseNpgsql(connectionString).UseSnakeCaseNamingConvention().Options;
        this.now = now;
        today = Day(now);
        month = new Period(today.Year, today.Month);
    }

    public static LoadVolume Expected { get; } = new(1, 4, 4, 1, QuoteCount, OpenQuoteCount, JobCount, JobCount * Installments, JobCount, ExpenseCount, TargetYear.MonthCount);

    public IReadOnlyList<LoadUser> Users => users;

    /// <summary>One per organization.</summary>
    public IReadOnlyList<LoadPublicQuote> PublicQuotes => publicQuotes;

    /// <summary>Creates the schema and everything in it.</summary>
    public async Task WriteAsync(string connectionString, string password, CancellationToken cancellationToken)
    {
        var db = new ScorecardDbContext(options, new OwnerOf(Guid.Empty));
        await using (db)
        {
            await db.Database.MigrateAsync(cancellationToken);
        }

        for (var i = 0; i < Organizations; i++)
        {
            await WriteOrganizationAsync(i, cancellationToken);
        }

        await WriteUsersAsync(connectionString, password, cancellationToken);

        // Autovacuum does this in a live database; here it would come at some moment in the middle of the load.
        var connection = new NpgsqlConnection(connectionString);
        await using (connection)
        {
            await connection.OpenAsync(cancellationToken);
            var analyze = new NpgsqlCommand("ANALYZE", connection);
            await using (analyze)
            {
                await analyze.ExecuteNonQueryAsync(cancellationToken);
            }
        }
    }

    /// <summary>Reads the volume back, one organization at a time (AC-2). Quotes and expenses count when they are of the last 12 months.</summary>
    public async Task<IReadOnlyList<LoadVolume>> CountAsync(CancellationToken cancellationToken)
    {
        var volumes = new List<LoadVolume>();
        var since = today.AddYears(-1);
        var sinceInstant = now.AddYears(-1);
        var due = month;
        foreach (var tenant in users.Select(u => u.TenantId).Distinct())
        {
            var db = new ScorecardDbContext(options, new OwnerOf(tenant));
            await using (db)
            {
                Task<int> People(Role role) => db.Users.CountAsync(u => u.TenantId == tenant && u.Role == role && u.PasswordHash != null, cancellationToken);

                volumes.Add(new LoadVolume(
                    await People(Role.Owner),
                    await People(Role.Sales),
                    await People(Role.Finance),
                    await People(Role.Viewer),
                    await db.Quotes.CountAsync(q => q.CreatedAt >= sinceInstant, cancellationToken),
                    await db.Quotes.CountAsync(q => q.Status == QuoteStatus.Draft || q.Status == QuoteStatus.Sent || q.Status == QuoteStatus.InRevision, cancellationToken),
                    await db.Jobs.CountAsync(j => j.Status == JobStatus.Active, cancellationToken),
                    await db.RevenueLines.CountAsync(cancellationToken),
                    await db.RevenueLines.CountAsync(l => l.Period == due, cancellationToken),
                    await db.Expenses.CountAsync(e => e.Date >= since, cancellationToken),
                    await db.MonthTargets.CountAsync(m => m.Amount != null, cancellationToken)));
            }
        }

        return volumes;
    }

    private static DateOnly Day(DateTimeOffset instant) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, Istanbul).DateTime);

    private static void Ok(DomainError? error)
    {
        if (error is not null)
        {
            throw new InvalidOperationException("Load data broke a rule: " + error.Code);
        }
    }

    private async Task WriteOrganizationAsync(int index, CancellationToken cancellationToken)
    {
        var random = new Random(17 + index);
        var tenant = Guid.CreateVersion7(now);
        var people = People(index, tenant);
        users.AddRange(people);

        var db = new ScorecardDbContext(options, new OwnerOf(tenant));
        await using (db)
        {
            db.Organizations.Add(new Organization(tenant, $"Yük Testi {index + 1} A.Ş.", "TRY", 1, "Europe/Istanbul"));
            await db.SaveChangesAsync(cancellationToken);

            // The database adds the starting categories with the organization (plan 0008, R-1).
            var categories = await db.ExpenseCategories.Select(c => c.Id).ToListAsync(cancellationToken);
            Customer[] customers = [.. Enumerable.Range(1, CustomerCount).Select(i => new Customer(Guid.CreateVersion7(now), tenant, $"Müşteri {i:D3} Ltd.", null, null, null, now.AddYears(-1)))];
            var quotes = Quotes(random, tenant, customers, [.. people.Where(p => p.Role == Role.Sales).Select(p => p.Id)]);
            var finance = people.First(p => p.Role == Role.Finance).Id;

            db.Customers.AddRange(customers);
            db.Quotes.AddRange(quotes);
            db.QuoteSequences.AddRange(quotes.GroupBy(q => q.Year).Select(g => new QuoteSequence { TenantId = tenant, Year = g.Key, Last = g.Max(q => q.Sequence) }));
            db.Jobs.AddRange(quotes.Where(q => q.Status == QuoteStatus.Won).Select((q, i) => JobOf(random, q, i + 1, finance)));
            db.JobSequences.Add(new JobSequence { TenantId = tenant, Last = JobCount });
            db.Expenses.AddRange(Enumerable.Range(0, ExpenseCount).Select(i => ExpenseOf(random, tenant, categories, i)));

            var targets = new TargetYear(tenant, today.Year, 1, now);
            targets.Set([.. Enumerable.Range(0, TargetYear.MonthCount).Select(i => (Money?)new Money(4_000_000m + (i * 100_000m)))], new Money?[TargetYear.QuarterCount], now);
            db.TargetYears.Add(targets);
            await db.SaveChangesAsync(cancellationToken);

            // Valid tomorrow too: the run may cross midnight.
            var shown = quotes.First(q => q.CheckLinkable(today.AddDays(1)) is null);
            publicQuotes.Add(new LoadPublicQuote(people[0].Email, shown.Id, shown.Number));
        }
    }

    /// <summary>Owner, 4 Sales, 4 Finance, Viewer. The Owner and Finance collect.</summary>
    private static List<LoadUser> People(int organization, Guid tenant)
    {
        Role[] roles = [Role.Owner, Role.Finance, Role.Finance, Role.Finance, Role.Finance, Role.Sales, Role.Sales, Role.Sales, Role.Sales, Role.Viewer];
        return [.. roles.Select((role, i) => new LoadUser(
            Guid.CreateVersion7(),
            tenant,
            $"kisi{i}@kurum{organization}.test",
            role,
            i < Collectors ? i : null,
            $"198.51.100.{(organization * UsersPerOrganization) + i + 1}"))];
    }

    /// <summary>In the order they were opened, so the numbers rise with the dates: 1,800 closed ones over the year, then 200 open ones.</summary>
    private List<Quote> Quotes(Random random, Guid tenant, Customer[] customers, Guid[] sales)
    {
        const int closed = QuoteCount - OpenQuoteCount;
        var quotes = new List<Quote>();
        var sequences = new Dictionary<int, int>();
        for (var i = 0; i < QuoteCount; i++)
        {
            var isOpen = i >= closed;
            var opened = isOpen
                ? now.AddDays(-40).AddHours((i - closed) * 38 * 24.0 / OpenQuoteCount)
                : now.AddDays(-360).AddHours(i * 319 * 24.0 / closed);
            var year = QuoteNumber.YearOf(opened, Istanbul);
            var sequence = sequences[year] = sequences.GetValueOrDefault(year) + 1;
            var amount = new Money(random.Next(10, 900) * 1000m);

            // Some of the open ones have expired meanwhile, as in a real pipeline.
            var validUntil = Day(opened).AddDays(isOpen && i % 7 == 0 ? 15 : 60);
            var (quote, error) = Quote.Open(
                Guid.CreateVersion7(opened), tenant, new QuoteNumber(year, sequence), customers[random.Next(customers.Length)].Id, $"{Works[random.Next(Works.Length)]} {i + 1}",
                amount, validUntil, "Montaj ve devreye alma dahil.", sales[i % sales.Length], opened, Day(opened));
            Ok(error);
            quotes.Add(quote!);
            if (isOpen && i % 5 == 0)
            {
                continue; // a draft
            }

            Ok(quote!.Send(opened.AddHours(4), Day(opened.AddHours(4))));
            if (i % 5 == 1)
            {
                var revised = opened.AddHours(20);
                Ok(quote.AddRevision(new Money(amount.Amount - 1000m), validUntil, null, revised, Day(revised)));
            }

            if (!isOpen)
            {
                var closing = opened.AddDays(random.Next(2, 30));
                Ok((i % 6) switch
                {
                    0 or 3 => quote.Win(closing),
                    1 => quote.Abandon(closing),
                    _ => quote.Lose((LossReason)random.Next(1, 5), closing),
                });
            }
        }

        return quotes;
    }

    /// <summary>
    /// Six installments that always cover last month, this month and the next one, so a run over the turn of
    /// a month still finds lines to collect (plan R-10). Most past lines are collected, the others are overdue.
    /// </summary>
    private Job JobOf(Random random, Quote quote, int sequence, Guid collectedBy)
    {
        var (allocation, wrong) = RevenueAllocation.Create(AllocationKind.Installments, month.AddMonths(-1 - (sequence % 4)), Installments, null);
        Ok(wrong);
        var opened = quote.ClosedAt!.Value;
        var (job, error) = Job.Open(Guid.CreateVersion7(opened), quote.TenantId, new JobNumber(sequence), quote.CustomerId, quote.Title, quote.Id, quote.WonAmount!.Value, allocation!, month, opened);
        Ok(error);
        foreach (var line in job!.Lines.Where(l => l.Period < month && random.Next(100) < 80).ToList())
        {
            var day = new DateOnly(line.Period.Year, line.Period.Month, random.Next(1, 29));
            Ok(job.Collect(line.Id, new CollectionEntry(day, line.Amount, null), collectedBy, today, now));
        }

        return job;
    }

    private Expense ExpenseOf(Random random, Guid tenant, List<Guid> categories, int index)
    {
        var monthly = index < MonthlyExpenseCount;
        var terms = new ExpenseTerms(
            today.AddDays(monthly ? -330 : -random.Next(0, 360)),
            categories[index % categories.Count],
            new Money(random.Next(500, 60_000)),
            $"Gider {index + 1}",
            monthly ? ExpenseRecurrence.Monthly : ExpenseRecurrence.None,
            null);
        var (expense, error) = Expense.Create(Guid.CreateVersion7(now), tenant, terms, now);
        Ok(error);
        return expense!;
    }

    /// <summary>Through Identity itself, so that signing in works as it does for a real account.</summary>
    private async Task WriteUsersAsync(string connectionString, string password, CancellationToken cancellationToken)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Scorecard"] = connectionString }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<ITenantContext>(_ => new OwnerOf(Guid.Empty));
        services.AddInfrastructure(configuration);
        var provider = services.BuildServiceProvider();
        await using (provider)
        {
            var scope = provider.CreateAsyncScope();
            await using (scope)
            {
                var identity = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
                foreach (var user in users)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var result = await identity.CreateAsync(
                        new AppUser { Id = user.Id, UserName = user.Email, Email = user.Email, EmailConfirmed = true, TenantId = user.TenantId, DisplayName = user.Email.Split('@')[0], Role = user.Role }, password);
                    if (!result.Succeeded)
                    {
                        throw new InvalidOperationException("Load user could not be created: " + string.Join(", ", result.Errors.Select(e => e.Code)));
                    }
                }
            }
        }
    }
}

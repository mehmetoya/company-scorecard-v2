using System.Linq.Expressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Scorecard.Application.Common;
using Scorecard.Application.Common.Import;
using Scorecard.Domain.Common;
using Scorecard.Domain.Customers;
using Scorecard.Domain.Expenses;
using Scorecard.Domain.Jobs;
using Scorecard.Domain.Organizations;
using Scorecard.Domain.Quotes;
using Scorecard.Domain.Targets;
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

    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<Quote> Quotes => Set<Quote>();

    public DbSet<QuoteRevision> QuoteRevisions => Set<QuoteRevision>();

    public DbSet<QuoteSequence> QuoteSequences => Set<QuoteSequence>();

    public DbSet<Job> Jobs => Set<Job>();

    public DbSet<RevenueLine> RevenueLines => Set<RevenueLine>();

    public DbSet<JobSequence> JobSequences => Set<JobSequence>();

    // Spec 0008.
    public DbSet<ExpenseCategory> ExpenseCategories => Set<ExpenseCategory>();

    public DbSet<Expense> Expenses => Set<Expense>();

    public DbSet<QuoteApprovalLink> QuoteApprovalLinks => Set<QuoteApprovalLink>();

    /// <summary>Append-only (BR-10), refused by a trigger like the event log.</summary>
    public DbSet<QuoteApproval> QuoteApprovals => Set<QuoteApproval>();

    /// <summary>Append-only (BR-10): the migration's trigger refuses UPDATE, DELETE and TRUNCATE.</summary>
    public DbSet<EventLogEntry> EventLog => Set<EventLogEntry>();

    public DbSet<TargetYear> TargetYears => Set<TargetYear>();

    public DbSet<MonthTarget> MonthTargets => Set<MonthTarget>();

    public DbSet<QuarterTarget> QuarterTargets => Set<QuarterTarget>();

    /// <summary>The longest text form of an IPv6 address, with a zone index.</summary>
    private const int IpAddressMaxLength = 64;

    private static readonly Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<Money, decimal> MoneyConverter =
        new(m => m.Amount, d => new Money(d));

    /// <summary>A month is stored as "YYYY-MM"; the text order is the calendar order.</summary>
    private static readonly Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<Period, string> PeriodConverter =
        new(p => p.ToString(), s => ReadPeriod(s));

    /// <summary>Spec 0005 stores a job's months as their first day (a date column).</summary>
    private static readonly Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<Period, DateOnly> MonthDateConverter =
        new(p => new DateOnly(p.Year, p.Month, 1), d => new Period(d.Year, d.Month));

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

            // Spec 0010, R-7: a link is found by its key's hash only.
            e.Property(u => u.LinkKeyHash).HasMaxLength(64);
            e.HasIndex(u => u.LinkKeyHash).IsUnique();
            e.Ignore(u => u.Status);
        });

        builder.Entity<RefreshToken>(e =>
        {
            e.HasKey(t => t.Id);
            e.Property(t => t.TokenHash).HasMaxLength(64).IsRequired();
            e.HasIndex(t => t.TokenHash).IsUnique();
            e.HasIndex(t => t.FamilyId);
            e.HasIndex(t => t.UserId);
        });

        builder.Entity<LoginThrottleEntry>(e =>
        {
            e.ToTable("login_throttle");
            e.HasKey(t => t.EmailHash);
            e.Property(t => t.EmailHash).HasMaxLength(64);
        });

        builder.Entity<Customer>(e =>
        {
            e.HasKey(c => c.Id);
            e.Property(c => c.Title).HasMaxLength(Customer.TitleMaxLength).IsRequired();
            e.Property(c => c.TitleKey).HasMaxLength(Customer.TitleMaxLength).IsRequired();
            e.Property(c => c.ContactName).HasMaxLength(Customer.ContactMaxLength);
            e.Property(c => c.Email).HasMaxLength(Customer.ContactMaxLength);
            e.Property(c => c.Phone).HasMaxLength(Customer.ContactMaxLength);

            // Spec 0012, R-10: a text[] column.
            e.PrimitiveCollection(c => c.Tags).ElementType(t => t.HasMaxLength(CustomerTags.MaxLength));

            // R-6: one title per organization, compared by its Turkish-folded key (plan 0003, R-3).
            e.HasIndex(c => new { c.TenantId, c.TitleKey }).IsUnique();
        });

        builder.Entity<Quote>(e =>
        {
            e.HasKey(q => q.Id);
            e.Property(q => q.Number).HasMaxLength(16).IsRequired();
            e.Property(q => q.Title).HasMaxLength(Quote.TitleMaxLength).IsRequired();
            e.Property(q => q.SearchText).HasMaxLength(Quote.TitleMaxLength + 32).IsRequired();
            e.Property(q => q.Status).HasConversion<string>().HasMaxLength(16);
            e.Property(q => q.LossReason).HasConversion<string>().HasMaxLength(16);
            e.Property(q => q.WonAmount).HasConversion(MoneyConverter).HasPrecision(18, 2);

            // R-11: PostgreSQL's xmin is the row version (plan 0003, R-1); a stale write fails.
            e.Property(q => q.Version).IsRowVersion();
            e.HasOne<Customer>().WithMany().HasForeignKey(q => q.CustomerId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(q => q.Revisions).WithOne().HasForeignKey(r => r.QuoteId).OnDelete(DeleteBehavior.Restrict);
            e.Navigation(q => q.Revisions).HasField("revisions").UsePropertyAccessMode(PropertyAccessMode.Field);
            e.Ignore(q => q.Current);
            e.Ignore(q => q.IsOpen);
            e.Ignore(q => q.LastSent);

            // BR-11: a number is given once per organization; plan 0003 R-9: the pipeline's filters.
            e.HasIndex(q => new { q.TenantId, q.Number }).IsUnique();
            e.HasIndex(q => new { q.TenantId, q.Year, q.Sequence }).IsUnique();
            e.HasIndex(q => new { q.TenantId, q.Status });
            e.HasIndex(q => new { q.TenantId, q.ResponsibleUserId });

            // Spec 0012, R-4: a row of an import becomes one quote, also when it is imported twice at once.
            e.Property(q => q.ImportKey).HasMaxLength(ImportKeys.Length);
            e.HasIndex(q => new { q.TenantId, q.ImportKey }).IsUnique().HasFilter("import_key IS NOT NULL");
        });

        builder.Entity<QuoteRevision>(e =>
        {
            // The domain sets the id; a revision reached through Quote.Revisions is then new (Added),
            // not an existing row to update.
            e.HasKey(r => r.Id);
            e.Property(r => r.Id).ValueGeneratedNever();
            e.Property(r => r.Amount).HasConversion(MoneyConverter).HasPrecision(18, 2);
            e.Property(r => r.ScopeNote).HasMaxLength(Quote.ScopeNoteMaxLength);
            e.Ignore(r => r.IsSent);

            // R-11 backstop: two parallel "add revision" requests cannot both write R1.
            e.HasIndex(r => new { r.QuoteId, r.Number }).IsUnique();
            e.HasIndex(r => r.TenantId);
        });

        builder.Entity<QuoteSequence>(e =>
        {
            e.HasKey(s => new { s.TenantId, s.Year });
            e.Property(s => s.Year).ValueGeneratedNever();
        });

        builder.Entity<EventLogEntry>(e =>
        {
            e.ToTable("event_log");
            e.HasKey(x => x.Id);
            e.Property(x => x.EntityType).HasMaxLength(32).IsRequired();
            e.Property(x => x.EventType).HasMaxLength(64).IsRequired();

            // Unbounded: a plan of 60 lines is logged whole (plan 0005, R-10).
            e.Property(x => x.Before);
            e.Property(x => x.After);
            e.Property(x => x.IpAddress).HasMaxLength(IpAddressMaxLength);
            e.HasIndex(x => new { x.TenantId, x.EntityId });
        });

        ConfigureTargets(builder);

        // Spec 0005: jobs and revenue plans.
        builder.Entity<Job>(e =>
        {
            e.HasKey(j => j.Id);
            e.Property(j => j.Number).HasMaxLength(16).IsRequired();
            e.Property(j => j.Title).HasMaxLength(Job.TitleMaxLength).IsRequired();
            e.Property(j => j.SearchText).HasMaxLength(Job.TitleMaxLength + 32).IsRequired();
            e.Property(j => j.ContractAmount).HasConversion(MoneyConverter).HasPrecision(18, 2);
            e.Property(j => j.Allocation).HasConversion<string>().HasMaxLength(16);
            e.Property(j => j.Status).HasConversion<string>().HasMaxLength(16);
            e.Property(j => j.FirstMonth).HasConversion(MonthDateConverter);
            e.Property(j => j.PlannedThrough).HasConversion(MonthDateConverter);
            e.Property(j => j.EndMonth).HasConversion(MonthDateConverter);
            e.Property(j => j.Version).IsRowVersion();
            e.HasOne<Customer>().WithMany().HasForeignKey(j => j.CustomerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Quote>().WithMany().HasForeignKey(j => j.QuoteId).OnDelete(DeleteBehavior.Restrict);

            // Cascade only so that a line taken out of the plan is deleted; jobs themselves never are.
            e.HasMany(j => j.Lines).WithOne().HasForeignKey(l => l.JobId).OnDelete(DeleteBehavior.Cascade);
            e.Navigation(j => j.Lines).HasField("lines").UsePropertyAccessMode(PropertyAccessMode.Field);
            e.Ignore(j => j.IsActive);
            e.Ignore(j => j.IsOpenEnded);
            e.Ignore(j => j.PlanTotal);

            // BR-11: a number is given once per organization; R-2: a quote opens one job.
            e.HasIndex(j => new { j.TenantId, j.Number }).IsUnique();
            e.HasIndex(j => new { j.TenantId, j.Sequence }).IsUnique();
            e.HasIndex(j => new { j.TenantId, j.QuoteId }).IsUnique().HasDatabaseName(JobStore.OneJobPerQuoteIndex);
            e.HasIndex(j => new { j.TenantId, j.Status });
        });

        builder.Entity<RevenueLine>(e =>
        {
            e.HasKey(l => l.Id);
            e.Property(l => l.Id).ValueGeneratedNever();
            e.Property(l => l.Period).HasConversion(MonthDateConverter);
            e.Property(l => l.Amount).HasConversion(MoneyConverter).HasPrecision(18, 2);
            e.Property(l => l.Status).HasConversion<string>().HasMaxLength(16);
            e.Ignore(l => l.IsWaiting);
            e.ToTable(t => t.HasCheckConstraint("ck_revenue_lines_amount_positive", "amount > 0"));

            // Spec 0006: a collected line says when and by whom; a waiting one carries neither.
            e.Property(l => l.CollectionNote).HasMaxLength(Job.CollectionNoteMaxLength);
            e.HasOne<RevenueLine>().WithMany().HasForeignKey(l => l.SplitFromId).OnDelete(DeleteBehavior.SetNull);
            e.ToTable(t => t.HasCheckConstraint(
                "ck_revenue_lines_collected",
                "(status = 'Collected' AND collected_on IS NOT NULL AND collected_by IS NOT NULL) OR (status <> 'Collected' AND collected_on IS NULL AND collected_by IS NULL AND collection_note IS NULL)"));
            e.HasIndex(l => new { l.TenantId, l.Status, l.Period });
        });

        builder.Entity<JobSequence>(e => e.HasKey(s => s.TenantId));

        // Spec 0008: expenses. The migration adds the starting categories with each organization.
        builder.Entity<ExpenseCategory>(e =>
        {
            e.HasKey(c => c.Id);
            e.Property(c => c.Name).HasMaxLength(ExpenseCategory.NameMaxLength).IsRequired();
            e.Property(c => c.NameKey).HasMaxLength(ExpenseCategory.NameMaxLength).IsRequired();
            e.HasIndex(c => new { c.TenantId, c.NameKey }).IsUnique();
        });

        builder.Entity<Expense>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Amount).HasConversion(MoneyConverter).HasPrecision(18, 2);
            e.Property(x => x.Description).HasMaxLength(Expense.DescriptionMaxLength);
            e.Property(x => x.Recurrence).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.LastMonth).HasConversion(MonthDateConverter);
            e.Property(x => x.Version).IsRowVersion();
            e.Ignore(x => x.IsMonthly);
            e.Ignore(x => x.FirstMonth);
            e.HasOne<ExpenseCategory>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t => t.HasCheckConstraint("ck_expenses_amount_positive", "amount > 0"));
            e.HasIndex(x => new { x.TenantId, x.Date });
            e.Property(x => x.ImportKey).HasMaxLength(ImportKeys.Length);
            e.HasIndex(x => new { x.TenantId, x.ImportKey }).IsUnique().HasFilter("import_key IS NOT NULL");
        });

        // Spec 0009: customer links and approvals.
        builder.Entity<QuoteApprovalLink>(e =>
        {
            e.HasKey(l => l.Id);
            e.Property(l => l.KeyHash).HasMaxLength(64).IsRequired();
            e.Property(l => l.Version).IsRowVersion();
            e.HasOne<Quote>().WithMany().HasForeignKey(l => l.QuoteId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(l => l.KeyHash).IsUnique();

            // R-1: a new link ends the old one, also when two are made at once.
            e.HasIndex(l => new { l.TenantId, l.QuoteId }).IsUnique().HasFilter("revoked_at IS NULL");
        });

        builder.Entity<QuoteApproval>(e =>
        {
            e.HasKey(a => a.Id);
            e.Property(a => a.Amount).HasConversion(MoneyConverter).HasPrecision(18, 2);
            e.Property(a => a.ApproverName).HasMaxLength(QuoteApproval.NameMaxLength).IsRequired();
            e.Property(a => a.IpAddress).HasMaxLength(IpAddressMaxLength).IsRequired();
            e.HasOne<Quote>().WithMany().HasForeignKey(a => a.QuoteId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<QuoteApprovalLink>().WithMany().HasForeignKey(a => a.LinkId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(a => new { a.TenantId, a.QuoteId }).IsUnique().HasDatabaseName(PublicQuoteStore.OneApprovalPerQuoteIndex);
        });

        foreach (var entityType in builder.Model.GetEntityTypes().Where(t => typeof(ITenantOwned).IsAssignableFrom(t.ClrType)))
        {
            var parameter = Expression.Parameter(entityType.ClrType, "e");
            var tenantId = Expression.Property(parameter, nameof(ITenantOwned.TenantId));
            var current = Expression.Property(Expression.Constant(this), nameof(CurrentTenantId));
            builder.Entity(entityType.ClrType).HasQueryFilter(Expression.Lambda(Expression.Equal(tenantId, current), parameter));
        }
    }

    /// <summary>Spec 0007 (plan 0007, R-1): a year with its months and hand-typed quarters; null amount = no target.</summary>
    private static void ConfigureTargets(ModelBuilder builder)
    {
        builder.Entity<TargetYear>(e =>
        {
            e.HasKey(y => y.Id);
            e.Property(y => y.Id).ValueGeneratedNever();
            e.Property(y => y.Version).IsRowVersion();
            e.Ignore(y => y.Months);
            e.Ignore(y => y.Quarters);
            e.Ignore(y => y.Total);
            e.HasMany<MonthTarget>("months").WithOne().HasForeignKey(m => m.TargetYearId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany<QuarterTarget>("quarters").WithOne().HasForeignKey(q => q.TargetYearId).OnDelete(DeleteBehavior.Restrict);

            // R-6: two parallel first saves cannot both open the year.
            e.HasIndex(y => new { y.TenantId, y.FiscalYear }).IsUnique();
        });

        builder.Entity<MonthTarget>(e =>
        {
            e.HasKey(m => m.Id);
            e.Property(m => m.Id).ValueGeneratedNever();
            e.Property(m => m.Period).HasConversion(PeriodConverter).HasMaxLength(7);
            e.Property(m => m.Amount).HasConversion(MoneyConverter).HasPrecision(18, 2);
            e.HasIndex(m => new { m.TenantId, m.Period }).IsUnique();
        });

        builder.Entity<QuarterTarget>(e =>
        {
            e.HasKey(q => q.Id);
            e.Property(q => q.Id).ValueGeneratedNever();
            e.Property(q => q.Amount).HasConversion(MoneyConverter).HasPrecision(18, 2);
            e.HasIndex(q => new { q.TargetYearId, q.Quarter }).IsUnique();
            e.HasIndex(q => q.TenantId);
        });
    }

    private static Period ReadPeriod(string text) =>
        new(int.Parse(text.AsSpan(0, 4), System.Globalization.CultureInfo.InvariantCulture), int.Parse(text.AsSpan(5, 2), System.Globalization.CultureInfo.InvariantCulture));
}

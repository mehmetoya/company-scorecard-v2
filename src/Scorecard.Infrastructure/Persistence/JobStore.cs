using Microsoft.EntityFrameworkCore;
using Npgsql;
using Scorecard.Application.Jobs;
using Scorecard.Domain.Common;
using Scorecard.Domain.Jobs;
using Scorecard.Domain.Quotes;
using Scorecard.Infrastructure.Identity;

namespace Scorecard.Infrastructure.Persistence;

/// <summary>
/// Jobs and their plans through the tenant filter only. Lines of one month list the remainder of a split
/// after the line it was split from (BR-13).
/// </summary>
internal sealed class JobStore(ScorecardDbContext db, UserDirectory users) : IJobStore
{
    /// <summary>One job per quote (spec 0005, R-2); named so its violation is told from any other.</summary>
    internal const string OneJobPerQuoteIndex = "ix_jobs_tenant_id_quote_id";

    public async Task<IReadOnlyList<JobListItem>> ListAsync(JobFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var rows = from j in db.Jobs.AsNoTracking()
                   join c in db.Customers on j.CustomerId equals c.Id
                   select new { Job = j, Customer = c };
        if (filter.Status is { } status)
        {
            rows = rows.Where(r => r.Job.Status == status);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var pattern = TurkishText.ContainsPattern(filter.Search);
            rows = rows.Where(r => EF.Functions.Like(r.Job.SearchText, pattern, @"\") || EF.Functions.Like(r.Customer.TitleKey, pattern, @"\"));
        }

        var list = await rows.OrderByDescending(r => r.Job.Sequence).Select(r => new { r.Job, r.Customer.Title }).ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. list.Select(r => new JobListItem(
            r.Job.Id, r.Job.Number, r.Job.Title, r.Job.CustomerId, r.Title, r.Job.ContractAmount,
            r.Job.Allocation, r.Job.InstallmentCount, r.Job.PlanEdited, r.Job.EndMonth?.ToString(), r.Job.Status))];
    }

    public Task<int> ActiveCountAsync(CancellationToken cancellationToken) =>
        db.Jobs.CountAsync(j => j.Status == JobStatus.Active, cancellationToken);

    public async Task<IReadOnlyList<OpenableQuote>> OpenableQuotesAsync(CancellationToken cancellationToken)
    {
        var rows = await (from q in db.Quotes.AsNoTracking()
                          join c in db.Customers on q.CustomerId equals c.Id
                          where q.Status == QuoteStatus.Won && !db.Jobs.Any(j => j.QuoteId == q.Id)
                          orderby q.Year descending, q.Sequence descending
                          select new { q.Id, q.Number, q.Title, Customer = c.Title, q.WonAmount })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return [.. rows.Select(r => new OpenableQuote(r.Id, r.Number, r.Title, r.Customer, r.WonAmount ?? Money.Zero))];
    }

    public Task<QuoteSource?> QuoteAsync(Guid quoteId, CancellationToken cancellationToken) =>
        db.Quotes.AsNoTracking()
            .Where(q => q.Id == quoteId)
            .Select(q => new QuoteSource(q.Number, q.CustomerId, q.Title, q.Status, q.WonAmount, db.Jobs.Any(j => j.QuoteId == q.Id)))
            .FirstOrDefaultAsync(cancellationToken);

    public Task<bool> CustomerExistsAsync(Guid customerId, CancellationToken cancellationToken) =>
        db.Customers.AnyAsync(c => c.Id == customerId, cancellationToken);

    public Task<Job?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.Jobs.Include(j => j.Lines).FirstOrDefaultAsync(j => j.Id == id, cancellationToken);

    public async Task<JobDetail?> DetailAsync(Guid id, DateOnly today, CancellationToken cancellationToken)
    {
        var job = await db.Jobs.AsNoTracking().Include(j => j.Lines).FirstOrDefaultAsync(j => j.Id == id, cancellationToken).ConfigureAwait(false);
        if (job is null)
        {
            return null;
        }

        var customer = await db.Customers.Where(c => c.Id == job.CustomerId).Select(c => c.Title).FirstAsync(cancellationToken).ConfigureAwait(false);
        var quote = job.QuoteId is { } quoteId
            ? await db.Quotes.Where(q => q.Id == quoteId).Select(q => q.Number).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false)
            : null;
        var names = await users.NamesAsync([.. job.Lines.Select(l => l.CollectedBy).OfType<Guid>().Distinct()], cancellationToken).ConfigureAwait(false);
        return new JobDetail(
            job.Id,
            job.Number,
            job.Title,
            job.CustomerId,
            customer,
            job.QuoteId,
            quote,
            job.ContractAmount,
            job.Allocation,
            job.InstallmentCount,
            job.PlanEdited,
            job.FirstMonth.ToString(),
            job.PlannedThrough?.ToString(),
            job.EndMonth?.ToString(),
            job.Status,
            job.PlanTotal,
            job.Version,
            today,
            [.. job.Lines.OrderBy(l => l.Period).ThenBy(l => l.SplitFromId is not null).ThenBy(l => l.Id).Select(l => new JobLineView(
                l.Id,
                l.Period.ToString(),
                l.Amount,
                l.Status,
                RevenueLine.DaysOverdue(job.Status, l.Status, l.Period, today),
                l.CollectedOn,
                l.CollectedBy is { } by ? names.GetValueOrDefault(by) : null,
                l.CollectionNote,
                l.SplitFromId is not null))]);
    }

    public async Task<IReadOnlyList<CollectionItem>> CollectionsAsync(CollectionView view, DateOnly today, CancellationToken cancellationToken)
    {
        var month = new Period(today.Year, today.Month);
        var rows = from l in db.RevenueLines.AsNoTracking()
                   join j in db.Jobs on l.JobId equals j.Id
                   join c in db.Customers on j.CustomerId equals c.Id
                   select new { Line = l, Job = j, Customer = c };
        rows = view switch
        {
            CollectionView.Collected => rows.Where(r => r.Line.Status == RevenueLineStatus.Collected)
                .OrderByDescending(r => r.Line.CollectedOn).ThenByDescending(r => r.Job.Sequence).ThenBy(r => r.Line.SplitFromId != null).ThenBy(r => r.Line.Id),
            _ => rows.Where(r => r.Line.Status == RevenueLineStatus.Waiting && r.Job.Status == JobStatus.Active)
                .Where(r => view == CollectionView.Overdue ? r.Line.Period < month : view == CollectionView.ThisMonth ? r.Line.Period == month : r.Line.Period > month)
                .OrderBy(r => r.Line.Period).ThenBy(r => r.Job.Sequence).ThenBy(r => r.Line.SplitFromId != null).ThenBy(r => r.Line.Id),
        };
        var list = await rows
            .Select(r => new { r.Line, JobId = r.Job.Id, r.Job.Number, r.Job.Title, r.Job.Status, r.Job.Version, Customer = r.Customer.Title })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var names = await users.NamesAsync([.. list.Select(r => r.Line.CollectedBy).OfType<Guid>().Distinct()], cancellationToken).ConfigureAwait(false);
        return [.. list.Select(r => new CollectionItem(
            r.JobId,
            r.Number,
            r.Title,
            r.Customer,
            r.Version,
            r.Line.Id,
            r.Line.Period.ToString(),
            r.Line.Amount,
            r.Line.Status,
            RevenueLine.DaysOverdue(r.Status, r.Line.Status, r.Line.Period, today),
            r.Line.CollectedOn,
            r.Line.CollectedBy is { } by ? names.GetValueOrDefault(by) : null,
            r.Line.CollectionNote,
            r.Line.SplitFromId is not null))];
    }

    public void Add(Job job) => db.Jobs.Add(job);

    public void Add(EventLogEntry entry) => db.EventLog.Add(entry);

    public async Task<JobSaveOutcome> SaveAsync(Job job, uint? expectedVersion, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);
        if (expectedVersion is { } version)
        {
            // R-9: the row is always rewritten and checked, also when only a line changed.
            var entry = db.Entry(job);
            entry.Property(j => j.Version).OriginalValue = version;
            entry.Property(j => j.UpdatedAt).IsModified = true;
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return JobSaveOutcome.Saved;
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return JobSaveOutcome.Changed;
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: OneJobPerQuoteIndex })
        {
            db.ChangeTracker.Clear();
            return JobSaveOutcome.QuoteHasJob;
        }
    }
}

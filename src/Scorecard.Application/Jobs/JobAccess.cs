using System.Globalization;
using FluentValidation;
using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Domain.Jobs;

namespace Scorecard.Application.Jobs;

/// <summary>A plan line; the collection fields are null while it waits. <see cref="IsRemainder"/>: left over from a partly collected line (BR-13).</summary>
public sealed record JobLineView(
    Guid Id, string Period, Money Amount, RevenueLineStatus Status, int DaysOverdue, DateOnly? CollectedOn, string? CollectedByName, string? Note, bool IsRemainder);

/// <summary>
/// A job with its plan. <see cref="PlanTotal"/> leaves out a cancelled job's waiting lines (R-7);
/// <see cref="Today"/> is the organization's day the overdue days were counted for.
/// </summary>
public sealed record JobDetail(
    Guid Id, string Number, string Title, Guid CustomerId, string CustomerTitle, Guid? QuoteId, string? QuoteNumber,
    Money ContractAmount, AllocationKind Allocation, int? InstallmentCount, bool PlanEdited, string FirstMonth, string? PlannedThrough, string? EndMonth,
    JobStatus Status, Money PlanTotal, uint Version, DateOnly Today, IReadOnlyList<JobLineView> Lines);

/// <summary>What every job command needs; built by each handler from its injected services.</summary>
public sealed record JobCommandContext(IJobStore Store, IOpenEndedPlans Plans, ITenantContext Caller, ICurrentOrganization Organization, TimeProvider Clock);

/// <summary>
/// The shared steps of the job messages: opening a job, and changing one (find, refuse a stale
/// version, apply the domain change, log it, save with the version check).
/// </summary>
public static class JobAccess
{
    public static readonly AppError NotFound = new(ErrorKind.NotFound, "not_found", "Kayıt bulunamadı.");

    public static readonly AppError Changed = new(ErrorKind.Conflict, "job_changed", "İş bu arada değişti; sayfayı yenileyip tekrar deneyin.");

    public static readonly AppError QuoteHasJob = new(ErrorKind.Conflict, "job_exists", "Bu teklifin işi zaten açılmış.");

    /// <summary>A rule about one input is a field error (400); a rule about the state is a conflict (409).</summary>
    public static AppError ToAppError(DomainError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        if (error == Job.LineUnknown)
        {
            return NotFound;
        }

        return error.Field is not null
            ? new AppError(ErrorKind.Validation, "validation", "Girilen bilgiler geçersiz.", new Dictionary<string, string[]>(StringComparer.Ordinal) { [error.Field] = [error.Message] })
            : new AppError(ErrorKind.Conflict, error.Code, error.Message);
    }

    public static void Version<T>(AbstractValidator<T> validator, Func<T, uint?> version)
    {
        ArgumentNullException.ThrowIfNull(validator);
        validator.RuleFor(c => version(c)).NotNull().WithMessage("İş sürümü eksik; sayfayı yenileyin.").OverridePropertyName("version");
    }

    /// <summary>
    /// Adds a new job and its event to the unit of work; the caller saves. The terms are checked before
    /// a number is taken, so a refused job costs none.
    /// </summary>
    public static async Task<(Job? Job, AppError? Error)> AddJobAsync(IJobStore store, IJobNumbers numbers, NewJob job, OrganizationNow now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(numbers);
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(now);
        var (allocation, planError) = RevenuePlanInput.Resolve(job.Plan, now.Month);
        var refused = planError ?? Job.CheckTerms(job.Title, job.Amount, allocation!, now.Month);
        if (refused is not null)
        {
            return (null, ToAppError(refused));
        }

        var number = new JobNumber(await numbers.NextAsync(cancellationToken).ConfigureAwait(false));
        var (opened, error) = Job.Open(Guid.CreateVersion7(now.Instant), job.TenantId, number, job.CustomerId, job.Title, job.QuoteId, job.Amount, allocation!, now.Month, now.Instant);
        if (error is not null)
        {
            return (null, ToAppError(error));
        }

        store.Add(opened!);
        store.Add(Event(opened!, "job.opened", null, Terms(opened!, job.QuoteNumber), job.ActorUserId, now));
        return (opened, null);
    }

    public static async Task<Result<JobDetail>> ChangeAsync(
        JobCommandContext context,
        Guid id,
        uint version,
        Func<Job, OrganizationNow, DomainError?> change,
        string eventType,
        Func<Job, string> describe,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(change);
        ArgumentNullException.ThrowIfNull(describe);
        var now = await context.Organization.NowAsync(context.Clock, cancellationToken).ConfigureAwait(false);
        var job = now is null ? null : await context.Store.FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (job is null)
        {
            return Result<JobDetail>.Fail(NotFound);
        }

        if (job.Version != version)
        {
            return Result<JobDetail>.Fail(Changed);
        }

        var before = describe(job);
        var error = change(job, now!);
        if (error is not null)
        {
            return Result<JobDetail>.Fail(ToAppError(error));
        }

        context.Store.Add(Event(job, eventType, before, describe(job), context.Caller.UserId, now!));
        return await context.Store.SaveAsync(job, version, cancellationToken).ConfigureAwait(false) == JobSaveOutcome.Saved
            ? await ReadAsync(context.Store, context.Plans, id, now!, cancellationToken).ConfigureAwait(false)
            : Result<JobDetail>.Fail(Changed);
    }

    /// <summary>The job as it is now, its plan first filled up to the horizon (R-5).</summary>
    public static async Task<Result<JobDetail>> ReadAsync(IJobStore store, IOpenEndedPlans plans, Guid id, OrganizationNow now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(plans);
        ArgumentNullException.ThrowIfNull(now);
        await plans.ExtendAsync(now.Month, now.Instant, cancellationToken).ConfigureAwait(false);
        var detail = await store.DetailAsync(id, now.Today, cancellationToken).ConfigureAwait(false);
        return detail is null ? Result<JobDetail>.Fail(NotFound) : Result<JobDetail>.Ok(detail);
    }

    /// <summary>The waiting lines as the event log records them: "2026-12 33333.33; 2027-01 66666.67".</summary>
    public static string WaitingLines(Job job)
    {
        ArgumentNullException.ThrowIfNull(job);
        var lines = job.Lines.Where(l => l.IsWaiting).OrderBy(l => l.Period).ThenBy(l => l.Id);
        var end = job.EndMonth is { } month ? $"until {month}: " : string.Empty;
        return end + string.Join("; ", lines.Select(l => $"{l.Period} {l.Amount}"));
    }

    /// <summary>
    /// One line and what was split off it, as the event log records them: "2026-11 4000.50 Collected
    /// 2026-12-25 (line …); rest 2026-11 5999.50 Waiting". The note stays out: free text does not belong
    /// in a record that can never be deleted (plan 0006, R-12).
    /// </summary>
    public static string Line(Job job, Guid lineId)
    {
        ArgumentNullException.ThrowIfNull(job);
        var line = job.Lines.FirstOrDefault(l => l.Id == lineId);
        if (line is null)
        {
            return string.Empty;
        }

        var rest = job.Lines.Where(l => l.SplitFromId == lineId).OrderBy(l => l.Id).Select(l => $"; rest {Text(l)}");
        return $"{Text(line)} (line {line.Id}){string.Concat(rest)}";

        static string Text(RevenueLine l) =>
            string.Create(CultureInfo.InvariantCulture, $"{l.Period} {l.Amount} {l.Status}") + (l.CollectedOn is { } on ? on.ToString(" yyyy-MM-dd", CultureInfo.InvariantCulture) : string.Empty);
    }

    private static string Terms(Job job, string? quoteNumber)
    {
        var count = job.InstallmentCount is { } n ? string.Create(CultureInfo.InvariantCulture, $"({n})") : string.Empty;
        var source = quoteNumber is null ? string.Empty : $" {quoteNumber}";
        return $"{job.Number} {job.Allocation}{count} {job.ContractAmount} from {job.FirstMonth}{source}";
    }

    private static EventLogEntry Event(Job job, string type, string? before, string? after, Guid actor, OrganizationNow now) =>
        new(Guid.CreateVersion7(now.Instant), job.TenantId, "Job", job.Id, type, before, after, actor, now.Instant);
}

/// <summary>What a job is opened with, from a quote or directly.</summary>
public sealed record NewJob(Guid TenantId, Guid CustomerId, string Title, Guid? QuoteId, string? QuoteNumber, Money Amount, RevenuePlanInput? Plan, Guid ActorUserId);

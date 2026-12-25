using System.Globalization;
using Scorecard.Domain.Common;

namespace Scorecard.Domain.Jobs;

/// <summary>A waiting line as the owner wants it: an existing one by id, or a new one without.</summary>
public sealed record PlanLineEdit(Guid? Id, Period Period, Money Amount);

/// <summary>A collection as Finance records it: the day the money came in, how much, and a note.</summary>
public sealed record CollectionEntry(DateOnly CollectedOn, Money Amount, string? Note);

/// <summary>
/// A contract and its revenue plan (spec 0005; BR-4, BR-12, BR-15). The plan's lines sum to the
/// contract amount, except for an open-ended job, whose contract amount is each month's amount.
/// Every change goes through a method that checks the status; a closed job refuses everything.
/// Each method returns null on success or the broken rule.
/// </summary>
public sealed class Job : ITenantOwned
{
    public const int TitleMaxLength = 200;
    public const int MaxPlanLines = 600;
    public const int CollectionNoteMaxLength = 500;

    public static readonly DomainError Closed = new("job_closed", "Kapalı iş değiştirilemez.");
    public static readonly DomainError HasWaitingLines = new("job_has_waiting_lines", "Bekleyen satır varken iş tamamlanamaz.");
    public static readonly DomainError MustEndFirst = new("job_not_ended", "Süresiz iş önce bir son ay seçilerek bitirilmeli.");
    public static readonly DomainError NotOpenEnded = new("job_not_open_ended", "Yalnız süresiz iş son ay seçilerek bitirilir.");
    public static readonly DomainError AlreadyEnded = new("job_already_ended", "Bu işin son ayı zaten seçilmiş.");
    public static readonly DomainError LineCollected = new("line_collected", "Tahsil edilmiş satır değiştirilemez.");
    public static readonly DomainError LineNotCollected = new("line_not_collected", "Bu satır tahsil edilmiş değil.");
    public static readonly DomainError LineUnknown = new("line_unknown", "Kayıt bulunamadı.");

    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    private readonly List<RevenueLine> lines = [];

    private Job()
    {
        Number = string.Empty;
        Title = string.Empty;
        SearchText = string.Empty;
    }

    private Job(Guid id, Guid tenantId, JobNumber number, Guid customerId, string title, Guid? quoteId, Money contractAmount, RevenueAllocation allocation, DateTimeOffset now)
    {
        Id = id;
        TenantId = tenantId;
        Number = number.ToString();
        Sequence = number.Sequence;
        CustomerId = customerId;
        Title = title;
        SearchText = TurkishText.Fold(Number + " " + title);
        QuoteId = quoteId;
        ContractAmount = contractAmount;
        Allocation = allocation.Kind;
        InstallmentCount = allocation.Kind == AllocationKind.Installments ? allocation.Months : null;
        FirstMonth = allocation.FirstMonth;
        Status = JobStatus.Active;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    /// <summary>"İŞ-001"; never reused (BR-11).</summary>
    public string Number { get; private set; }

    public int Sequence { get; private set; }

    public Guid CustomerId { get; private set; }

    public string Title { get; private set; }

    /// <summary>Number and title, folded by Turkish rules (list search).</summary>
    public string SearchText { get; private set; }

    /// <summary>The won quote the job was opened from; null for a direct job (BR-4).</summary>
    public Guid? QuoteId { get; private set; }

    /// <summary>The plan's total; for an open-ended job, each month's amount.</summary>
    public Money ContractAmount { get; private set; }

    public AllocationKind Allocation { get; private set; }

    public int? InstallmentCount { get; private set; }

    /// <summary>The owner has rewritten the lines the template gave.</summary>
    public bool PlanEdited { get; private set; }

    public Period FirstMonth { get; private set; }

    /// <summary>
    /// Open-ended jobs only: the last month that was ever planned. A month is planned once, so a line
    /// the owner removed never comes back when the plan is extended (plan 0005, R-1/R-2).
    /// </summary>
    public Period? PlannedThrough { get; private set; }

    /// <summary>The last month chosen for an open-ended job (R-5); null while it runs on.</summary>
    public Period? EndMonth { get; private set; }

    public JobStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    /// <summary>Changes with every change of the job or its plan, so the row is always rewritten (R-9).</summary>
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>The row version the database keeps (PostgreSQL xmin); a stale one is refused (R-9).</summary>
    public uint Version { get; private set; }

    public IReadOnlyList<RevenueLine> Lines => lines;

    public bool IsActive => Status == JobStatus.Active;

    public bool IsOpenEnded => Allocation == AllocationKind.OpenEnded;

    /// <summary>R-7: a cancelled job's waiting lines count in no total.</summary>
    public Money PlanTotal => Money.Sum(lines.Where(l => !l.IsWaiting || Status != JobStatus.Cancelled).Select(l => l.Amount));

    /// <summary>What <see cref="Open"/> would refuse, so nothing (a number, a won quote) is spent on it.</summary>
    public static DomainError? CheckTerms(string title, Money amount, RevenueAllocation allocation, Period currentMonth)
    {
        ArgumentNullException.ThrowIfNull(allocation);
        var trimmed = (title ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            return new DomainError("title_required", "Başlık girin.", "title");
        }

        if (trimmed.Length > TitleMaxLength)
        {
            return new DomainError("title_too_long", "Başlık en çok 200 karakter olabilir.", "title");
        }

        return amount <= Money.Zero
            ? new DomainError("amount_not_positive", "Tutar 0'dan büyük olmalı.", "amount")
            : allocation.Plan(amount, currentMonth).Error;
    }

    /// <summary>R-2/R-3: an active job with its whole plan.</summary>
    public static (Job? Job, DomainError? Error) Open(
        Guid id, Guid tenantId, JobNumber number, Guid customerId, string title, Guid? quoteId, Money amount, RevenueAllocation allocation, Period currentMonth, DateTimeOffset now)
    {
        var error = CheckTerms(title, amount, allocation, currentMonth);
        if (error is not null)
        {
            return (null, error);
        }

        var job = new Job(id, tenantId, number, customerId, title.Trim(), quoteId, amount, allocation, now);
        foreach (var planned in allocation.Plan(amount, currentMonth).Lines)
        {
            job.AddLine(planned.Period, planned.Amount, now);
        }

        if (job.IsOpenEnded)
        {
            job.PlannedThrough = currentMonth.AddMonths(RevenueAllocation.HorizonMonths);
        }

        return (job, null);
    }

    /// <summary>R-5: does the plan miss a month that has entered the horizon?</summary>
    public bool NeedsExtension(Period currentMonth) =>
        IsActive && IsOpenEnded && EndMonth is null && PlannedThrough < currentMonth.AddMonths(RevenueAllocation.HorizonMonths);

    /// <summary>R-5: adds the months that entered the 12-month horizon since the last extension; false when none did.</summary>
    public bool Extend(Period currentMonth, DateTimeOffset now)
    {
        if (!NeedsExtension(currentMonth))
        {
            return false;
        }

        PlanThrough(currentMonth.AddMonths(RevenueAllocation.HorizonMonths), now);
        UpdatedAt = now;
        return true;
    }

    /// <summary>
    /// R-6: the waiting lines become exactly these; collected lines stay. Unless the job is
    /// open-ended, collected and waiting together must equal the contract amount.
    /// </summary>
    public DomainError? EditPlan(IReadOnlyList<PlanLineEdit> waiting, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(waiting);
        var error = CheckEdit(waiting);
        if (error is not null)
        {
            return error;
        }

        var kept = waiting.Where(e => e.Id is not null).ToDictionary(e => e.Id!.Value);
        lines.RemoveAll(l => l.IsWaiting && !kept.ContainsKey(l.Id));
        foreach (var line in lines.Where(l => l.IsWaiting))
        {
            line.Edit(kept[line.Id].Period, kept[line.Id].Amount);
        }

        foreach (var added in waiting.Where(e => e.Id is null))
        {
            AddLine(added.Period, added.Amount, now);
        }

        PlanEdited = true;
        UpdatedAt = now;
        return null;
    }

    /// <summary>
    /// R-5: an open-ended job gets its last month. Later waiting lines leave the plan, collected ones
    /// stay; a last month beyond the horizon is planned at once, since the job is now bounded (BR-15).
    /// </summary>
    public DomainError? End(Period lastMonth, Period currentMonth, DateTimeOffset now)
    {
        if (!IsActive)
        {
            return Closed;
        }

        if (!IsOpenEnded)
        {
            return NotOpenEnded;
        }

        if (EndMonth is not null)
        {
            return AlreadyEnded;
        }

        if (lastMonth < FirstMonth)
        {
            return new DomainError("last_month_before_first", "Son ay ilk aydan önce olamaz.", "lastMonth");
        }

        if (lastMonth > currentMonth.AddMonths(RevenueAllocation.MaxMonths))
        {
            return new DomainError("last_month_too_late", "Son ay en çok 60 ay ileride olabilir.", "lastMonth");
        }

        if (PlannedThrough < lastMonth)
        {
            PlanThrough(lastMonth, now);
        }

        lines.RemoveAll(l => l.IsWaiting && l.Period > lastMonth);
        PlannedThrough = lastMonth;
        EndMonth = lastMonth;
        UpdatedAt = now;
        return null;
    }

    /// <summary>R-7: only once nothing is waiting; an open-ended job is ended first.</summary>
    public DomainError? Complete(DateTimeOffset now)
    {
        if (!IsActive)
        {
            return Closed;
        }

        if (IsOpenEnded && EndMonth is null)
        {
            return MustEndFirst;
        }

        return lines.Any(l => l.IsWaiting) ? HasWaitingLines : Close(JobStatus.Completed, now);
    }

    /// <summary>R-7: the waiting lines stay to be seen but count nowhere.</summary>
    public DomainError? Cancel(DateTimeOffset now) => IsActive ? Close(JobStatus.Cancelled, now) : Closed;

    /// <summary>
    /// Spec 0006 R-1, R-2: a waiting line is collected. When less than the whole came in, the line keeps
    /// the collected part and the rest waits in the same month as a new, linked line, so the plan's
    /// total does not change (BR-12, BR-13).
    /// </summary>
    public DomainError? Collect(Guid lineId, CollectionEntry entry, Guid collectedBy, DateOnly today, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (!IsActive)
        {
            return Closed;
        }

        var line = lines.Find(l => l.Id == lineId);
        if (line is null)
        {
            return LineUnknown;
        }

        if (!line.IsWaiting)
        {
            return LineCollected;
        }

        var note = string.IsNullOrWhiteSpace(entry.Note) ? null : entry.Note.Trim();
        if (CheckCollection(line, entry, note, today) is { } error)
        {
            return error;
        }

        var rest = line.Amount - entry.Amount;
        line.Collect(entry.Amount, entry.CollectedOn, collectedBy, note);
        if (rest > Money.Zero)
        {
            lines.Add(new RevenueLine(Guid.CreateVersion7(now), TenantId, Id, line.Period, rest, line.Id));
        }

        UpdatedAt = now;
        return null;
    }

    /// <summary>Spec 0006 R-5, BR-14: a line marked by mistake waits again, in a past month too; a split stays split.</summary>
    public DomainError? UndoCollection(Guid lineId, DateTimeOffset now)
    {
        if (!IsActive)
        {
            return Closed;
        }

        var line = lines.Find(l => l.Id == lineId);
        if (line is null)
        {
            return LineUnknown;
        }

        if (line.IsWaiting)
        {
            return LineNotCollected;
        }

        line.UndoCollection();
        UpdatedAt = now;
        return null;
    }

    private static DomainError? CheckCollection(RevenueLine line, CollectionEntry entry, string? note, DateOnly today)
    {
        if (entry.CollectedOn > today)
        {
            return new DomainError("collected_in_future", "Tahsil tarihi bugünden sonra olamaz.", "collectedOn");
        }

        if (entry.CollectedOn.Year < 2000)
        {
            return new DomainError("collected_too_early", "Tahsil tarihi 2000 yılından önce olamaz.", "collectedOn");
        }

        if (entry.Amount <= Money.Zero)
        {
            return new DomainError("amount_not_positive", "Tutar 0'dan büyük olmalı.", "amount");
        }

        if (entry.Amount > line.Amount)
        {
            return new DomainError("amount_above_line", string.Create(Turkish, $"Tutar satırdan büyük olamaz; en çok ₺{line.Amount.Amount:N2}."), "amount");
        }

        return note?.Length > CollectionNoteMaxLength
            ? new DomainError("note_too_long", "Not en çok 500 karakter olabilir.", "note")
            : null;
    }

    private DomainError? CheckEdit(IReadOnlyList<PlanLineEdit> waiting)
    {
        if (!IsActive)
        {
            return Closed;
        }

        if (waiting.Count > MaxPlanLines)
        {
            return new DomainError("too_many_lines", "Plan en çok 600 satır olabilir.", "lines");
        }

        var seen = new HashSet<Guid>();
        for (var i = 0; i < waiting.Count; i++)
        {
            var edit = waiting[i];
            if (edit.Id is { } id)
            {
                var line = lines.Find(l => l.Id == id);
                if (line is null || !seen.Add(id))
                {
                    return LineUnknown;
                }

                if (!line.IsWaiting)
                {
                    return LineCollected;
                }
            }

            if (edit.Amount <= Money.Zero)
            {
                return new DomainError("amount_not_positive", "Tutar 0'dan büyük olmalı.", LineField(i, "amount"));
            }

            if (edit.Period.Year > RevenueAllocation.LastYear)
            {
                return new DomainError("month_out_of_range", "Plan 2000 ile 2099 arasında olmalı.", LineField(i, "period"));
            }

            // Beyond it the month would be planned a second time when it enters the horizon.
            if (IsOpenEnded && edit.Period > PlannedThrough)
            {
                return new DomainError("month_beyond_plan", $"Süresiz işte satır en çok {PlannedThrough} ayında olabilir.", LineField(i, "period"));
            }
        }

        return IsOpenEnded ? null : CheckTotal(waiting);
    }

    private DomainError? CheckTotal(IReadOnlyList<PlanLineEdit> waiting)
    {
        var total = Money.Sum(lines.Where(l => !l.IsWaiting).Select(l => l.Amount)) + Money.Sum(waiting.Select(e => e.Amount));
        if (total == ContractAmount)
        {
            return null;
        }

        var (difference, word) = total < ContractAmount ? (ContractAmount - total, "eksik") : (total - ContractAmount, "fazla");
        return new DomainError("plan_total_mismatch", string.Create(Turkish, $"Satırların toplamı sözleşme tutarından ₺{difference.Amount:N2} {word}."), "lines");
    }

    public static string LineField(int index, string field) => string.Create(CultureInfo.InvariantCulture, $"lines[{index}].{field}");

    private void PlanThrough(Period last, DateTimeOffset now)
    {
        for (var month = PlannedThrough!.Value.AddMonths(1); month <= last; month = month.AddMonths(1))
        {
            AddLine(month, ContractAmount, now);
        }

        PlannedThrough = last;
    }

    private void AddLine(Period period, Money amount, DateTimeOffset now) =>
        lines.Add(new RevenueLine(Guid.CreateVersion7(now), TenantId, Id, period, amount));

    private DomainError? Close(JobStatus outcome, DateTimeOffset now)
    {
        Status = outcome;
        ClosedAt = now;
        UpdatedAt = now;
        return null;
    }
}

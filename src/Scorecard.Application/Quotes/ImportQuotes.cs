using System.Globalization;
using FluentValidation;
using Mediator;
using Scorecard.Application.Common;
using Scorecard.Application.Common.Import;
using Scorecard.Domain.Common;
using Scorecard.Domain.Customers;
using Scorecard.Domain.Organizations;
using Scorecard.Domain.Quotes;

namespace Scorecard.Application.Quotes;

/// <summary>Spec 0012, R-1: the file a user fills in.</summary>
[AllowRoles(Role.Owner, Role.Sales)]
public sealed record GetQuoteTemplateQuery : IQuery<Result<TemplateFile>>;

public sealed class GetQuoteTemplateQueryHandler(IWorkbookFiles files) : IQueryHandler<GetQuoteTemplateQuery, Result<TemplateFile>>
{
    public ValueTask<Result<TemplateFile>> Handle(GetQuoteTemplateQuery query, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Result<TemplateFile>.Ok(files.Write(QuoteImport.Sheet)));
}

/// <summary>Spec 0012, R-2: the preview and, with <paramref name="Save"/>, the import of the same file.</summary>
[AllowRoles(Role.Owner, Role.Sales)]
public sealed record ImportQuotesCommand(byte[] File, bool Save) : ICommand<Result<ImportReport>>;

public sealed class ImportQuotesCommandHandler(
    ImportRun run, IQuoteImports quotes, IQuoteNumbers numbers, ITenantContext caller, ICurrentOrganization organization, TimeProvider clock)
    : ICommandHandler<ImportQuotesCommand, Result<ImportReport>>
{
    public async ValueTask<Result<ImportReport>> Handle(ImportQuotesCommand command, CancellationToken cancellationToken) =>
        await run.RunAsync(
            new QuoteImport(quotes, numbers, caller, organization, clock, caller.Role == Role.Sales ? await quotes.OwnEmailAsync(cancellationToken).ConfigureAwait(false) : null),
            command.File, command.Save, cancellationToken).ConfigureAwait(false);
}

/// <summary>A row as it was written, without the values of its wrong cells: names and e-mails are looked up later.</summary>
internal sealed record ImportedQuote(string? Customer, string? Title, string? Amount, DateOnly? ValidUntil, DateOnly? SentOn, string? Responsible, string? ScopeNote)
{
    public Money Price => new(QuoteAccess.ParseAmount(Amount)!.Value);
}

/// <summary>The form's own rules, without the ones that depend on today (plan 0012, R-5/R-15).</summary>
internal sealed class ImportedQuoteValidator : AbstractValidator<ImportedQuote>
{
    private const int EmailMaxLength = 256;

    public ImportedQuoteValidator()
    {
        RuleFor(r => r.Customer).Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Müşterinin unvanını girin.")
            .MaximumLength(Customer.TitleMaxLength).WithMessage("Unvan en çok 200 karakter olabilir.")
            .OverridePropertyName("customer");
        QuoteAccess.Title(this, r => r.Title);
        QuoteAccess.Amount(this, r => r.Amount);
        RuleFor(r => r.ValidUntil).NotNull().WithMessage("Geçerlilik tarihi girin.").OverridePropertyName("validUntil");
        RuleFor(r => r.Responsible).MaximumLength(EmailMaxLength).WithMessage("E-posta en çok 256 karakter olabilir.").OverridePropertyName("responsible");
        QuoteAccess.ScopeNote(this, r => r.ScopeNote);
    }
}

/// <summary>Spec 0012, R-8: open quotes, drafts or already sent ones.</summary>
/// <param name="onlyFor">
/// The normalized e-mail of a Sales caller, who imports own quotes only; null for the Owner. Their rows are
/// told apart by this address, so an answer never says that a colleague's row was imported before (B-49).
/// </param>
internal sealed class QuoteImport(
    IQuoteImports quotes, IQuoteNumbers numbers, ITenantContext caller, ICurrentOrganization organization, TimeProvider clock, string? onlyFor) : IImportKind<ImportedQuote>
{
    private const string CustomerColumn = "Müşteri";
    private const string Title = "Teklif başlığı";
    private const string Amount = "Tutar";
    private const string ValidUntil = "Geçerlilik tarihi";
    private const string SentOn = "Gönderim tarihi";
    private const string Responsible = "Sorumlu e-postası";
    private const string ScopeNote = "Kapsam notu";

    public static readonly SheetTemplate Sheet = new(
        "Açık teklifler",
        "acik-teklif-sablonu.xlsx",
        [
            new SheetColumn(CustomerColumn, true, ColumnFormat.Text, "Kayıtlı müşterinin unvanı. Müşteri yoksa önce müşterileri aktarın.", "Vega Otomasyon"),
            new SheetColumn(Title, true, ColumnFormat.Text, "En çok 200 karakter.", "Hat kontrol yazılımı"),
            new SheetColumn(Amount, true, ColumnFormat.Amount, "KDV hariç, kuruşsuz tam lira.", "480.000"),
            new SheetColumn(ValidUntil, true, ColumnFormat.Date, "Gün.ay.yıl. Gönderilmiş teklifte geçmiş bir gün olabilir.", "15.01.2027"),
            new SheetColumn(SentOn, false, ColumnFormat.Date, "Teklifi müşteriye gönderdiğiniz gün. Boşsa teklif taslak olur.", "02.12.2026"),
            new SheetColumn(Responsible, false, ColumnFormat.Text, "Sahip ya da Satış rolündeki kullanıcının e-postası. Boşsa sorumlu dosyayı yükleyendir.", "satis@firma.example"),
            new SheetColumn(ScopeNote, false, ColumnFormat.Text, "En çok 2000 karakter.", "Kurulum ve eğitim dahil"),
        ],
        [
            "Yalnız açık teklifleri yazın; kazanılan ve kaybedilen teklifler aktarılmaz.",
            "Teklif numarasını sistem verir.",
        ]);

    private static readonly ImportedQuoteValidator Rules = new();

    private OrganizationNow? now;
    private IReadOnlyDictionary<string, ImportCustomer> customers = new Dictionary<string, ImportCustomer>();
    private IReadOnlyDictionary<string, Guid> assignees = new Dictionary<string, Guid>();

    public SheetTemplate Template => Sheet;

    public string Name => "quotes";

    public bool RepeatsAreRecords => true;

    private OrganizationNow Now => now ?? throw new InvalidOperationException("PrepareAsync runs first.");

    public ImportedQuote Read(RowCells cells)
    {
        var row = new ImportedQuote(
            cells.Text(CustomerColumn), cells.Text(Title), cells.Amount(Amount), cells.Date(ValidUntil), cells.Date(SentOn), cells.Text(Responsible), cells.Text(ScopeNote));
        cells.Fail(Rules.Validate(row), ColumnOf);
        if (onlyFor is not null && row.Responsible is { } named && quotes.NormalizeEmail(named) != onlyFor)
        {
            // Before the row is looked for, and one answer for every address: neither the row nor the account shows.
            cells.Fail(Responsible, "Yalnız kendi teklifinizi aktarabilirsiniz. Hücreyi boş bırakın ya da kendi e-postanızı yazın.");
        }

        return row with
        {
            Customer = cells.IsWrong(CustomerColumn) ? null : row.Customer,
            Responsible = cells.IsWrong(Responsible) ? null : row.Responsible,
        };
    }

    public string? Identity(ImportedQuote row) => ImportKeys.Join(
        Customer.KeyOf(row.Customer!),
        row.Title,
        row.Price.ToString(),
        Iso(row.ValidUntil),
        Iso(row.SentOn),
        row.Responsible is null ? onlyFor : quotes.NormalizeEmail(row.Responsible),
        row.ScopeNote);

    public Task<IReadOnlySet<string>> KnownAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken) => quotes.KnownKeysAsync(keys, cancellationToken);

    public async Task PrepareAsync(IReadOnlyCollection<ImportedQuote> rows, CancellationToken cancellationToken)
    {
        now = await organization.NowAsync(clock, cancellationToken).ConfigureAwait(false) ?? throw new InvalidOperationException("The caller has no organization.");
        customers = await quotes.CustomersAsync([.. rows.Select(r => r.Customer).OfType<string>().Select(Customer.KeyOf).Distinct(StringComparer.Ordinal)], cancellationToken).ConfigureAwait(false);
        assignees = await quotes.AssigneesAsync([.. rows.Select(r => r.Responsible).OfType<string>().Select(quotes.NormalizeEmail).Distinct(StringComparer.Ordinal)], cancellationToken).ConfigureAwait(false);
    }

    public void Check(ImportedQuote row, RowCells cells)
    {
        if (row.Customer is not null && !customers.ContainsKey(Customer.KeyOf(row.Customer)))
        {
            cells.Fail(CustomerColumn, "Bu unvanda müşteri yok. Önce müşteriyi ekleyin ya da unvanı düzeltin.");
        }

        if (ResponsibleOf(row) is null)
        {
            cells.Fail(Responsible, "Bu e-postayla etkin bir Sahip ya da Satış kullanıcısı yok.");
        }

        // An unread sending date may have been any day; an unread validity breaks no rule of its own.
        if (!cells.IsWrong(SentOn))
        {
            cells.Fail(Quote.CheckImportedDates(row.ValidUntil ?? DateOnly.MaxValue, row.SentOn, Now.Today), ColumnOf);
        }
    }

    public void FailRepeated(RowCells cells, int firstRow) => throw new InvalidOperationException("Two quotes that say the same are two quotes.");

    public Money? AmountOf(ImportedQuote row) => row.Price;

    public IReadOnlyList<string?> Show(ImportedQuote row) =>
        [row.Customer, row.Title, row.Price.ToString(), Iso(row.ValidUntil), Iso(row.SentOn), row.Responsible, row.ScopeNote];

    public async Task AddAsync(IReadOnlyList<(ImportedQuote Row, string Key)> rows, CancellationToken cancellationToken)
    {
        var year = QuoteNumber.YearOf(Now.Instant, Now.TimeZone);
        var first = await numbers.ReserveAsync(year, rows.Count, cancellationToken).ConfigureAwait(false);
        var added = new List<Quote>(rows.Count);
        var events = new List<EventLogEntry>(rows.Count * 2);
        foreach (var (row, key) in rows)
        {
            var (quote, error) = Quote.Import(
                Guid.CreateVersion7(Now.Instant), caller.TenantId, new QuoteNumber(year, first + added.Count), customers[Customer.KeyOf(row.Customer!)].Id, row.Title!, row.Price,
                row.ValidUntil!.Value, row.ScopeNote, ResponsibleOf(row)!.Value, row.SentOn, SentAt(row.SentOn), key, Now.Instant, Now.Today);
            if (quote is null)
            {
                throw new InvalidOperationException($"A checked row was refused: {error?.Code}.");
            }

            added.Add(quote);
            events.Add(Event(quote, "quote.opened", null, "Draft R0"));
            if (row.SentOn is { } sentOn)
            {
                events.Add(Event(quote, "quote.sent", "Draft R0", $"{QuoteAccess.StatusAndRevision(quote)} on {Iso(sentOn)}"));
            }
        }

        quotes.Add(added, events);
    }

    private static string ColumnOf(string field) => field switch
    {
        "customer" => CustomerColumn,
        "title" => Title,
        "amount" => Amount,
        "validUntil" => ValidUntil,
        "sentOn" => SentOn,
        "responsible" => Responsible,
        "scopeNote" => ScopeNote,
        _ => throw new ArgumentOutOfRangeException(nameof(field), field, "No column takes this field."),
    };

    private static string? Iso(DateOnly? date) => date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private Guid? ResponsibleOf(ImportedQuote row) => row.Responsible is null
        ? caller.UserId
        : assignees.TryGetValue(quotes.NormalizeEmail(row.Responsible), out var found) ? found : null;

    /// <summary>The file knows the day only: noon of that day, and not later than now (plan 0012, R-6).</summary>
    private DateTimeOffset? SentAt(DateOnly? sentOn)
    {
        if (sentOn is not { } day)
        {
            return null;
        }

        var noon = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(new TimeOnly(12, 0)), Now.TimeZone));
        return noon < Now.Instant ? noon : Now.Instant;
    }

    private EventLogEntry Event(Quote quote, string type, string? before, string after) =>
        new(Guid.CreateVersion7(Now.Instant), caller.TenantId, "Quote", quote.Id, type, before, after, caller.UserId, Now.Instant);
}

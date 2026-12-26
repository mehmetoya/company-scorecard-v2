using Mediator;
using Scorecard.Application.Common;
using Scorecard.Application.Common.Import;
using Scorecard.Domain.Common;
using Scorecard.Domain.Customers;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Customers;

/// <summary>Spec 0012, R-1: the file a user fills in.</summary>
[AllowRoles(Role.Owner, Role.Sales)]
public sealed record GetCustomerTemplateQuery : IQuery<Result<TemplateFile>>;

public sealed class GetCustomerTemplateQueryHandler(IWorkbookFiles files) : IQueryHandler<GetCustomerTemplateQuery, Result<TemplateFile>>
{
    public ValueTask<Result<TemplateFile>> Handle(GetCustomerTemplateQuery query, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Result<TemplateFile>.Ok(files.Write(CustomerImport.Sheet)));
}

/// <summary>Spec 0012, R-2: the preview and, with <paramref name="Save"/>, the import of the same file.</summary>
[AllowRoles(Role.Owner, Role.Sales)]
public sealed record ImportCustomersCommand(byte[] File, bool Save) : ICommand<Result<ImportReport>>;

public sealed class ImportCustomersCommandHandler(ImportRun run, ICustomerImports customers, ITenantContext caller, TimeProvider clock)
    : ICommandHandler<ImportCustomersCommand, Result<ImportReport>>
{
    public async ValueTask<Result<ImportReport>> Handle(ImportCustomersCommand command, CancellationToken cancellationToken) =>
        await run.RunAsync(new CustomerImport(customers, caller, clock), command.File, command.Save, cancellationToken).ConfigureAwait(false);
}

/// <summary>A customer is found again by its title; one that exists is skipped and its card stays as it is (R-4).</summary>
internal sealed class CustomerImport(ICustomerImports customers, ITenantContext caller, TimeProvider clock) : IImportKind<CreateCustomerCommand>
{
    private const string Title = "Unvan";
    private const string Contact = "İletişim kişisi";
    private const string Email = "E-posta";
    private const string Phone = "Telefon";
    private const string Tags = "Etiketler";

    /// <summary>Longer than any ten tags; a longer cell is not split at all.</summary>
    private const int TagCellMaxLength = 500;

    public static readonly SheetTemplate Sheet = new(
        "Müşteriler",
        "musteri-sablonu.xlsx",
        [
            new SheetColumn(Title, true, ColumnFormat.Text, "Müşterinin adı, en çok 200 karakter. Aynı unvan iki kez yazılamaz.", "Vega Otomasyon"),
            new SheetColumn(Contact, false, ColumnFormat.Text, "Görüştüğünüz kişi.", "Deniz Ak"),
            new SheetColumn(Email, false, ColumnFormat.Text, "İletişim e-postası.", "deniz@vega.example"),
            new SheetColumn(Phone, false, ColumnFormat.Text, "Yazdığınız gibi saklanır.", "0312 555 01 01"),
            new SheetColumn(Tags, false, ColumnFormat.Text, "Virgülle ayırın. En çok 10 etiket, her biri en çok 30 karakter.", "sanayi, bayi"),
        ],
        ["Kayıtlı bir müşteriyle aynı unvandaki satır atlanır; kartı değişmez."]);

    private static readonly CreateCustomerCommandValidator Rules = new();

    public SheetTemplate Template => Sheet;

    public string Name => "customers";

    public bool RepeatsAreRecords => false;

    public CreateCustomerCommand Read(RowCells cells)
    {
        var tags = cells.Text(Tags);
        if (tags?.Length > TagCellMaxLength)
        {
            cells.Fail(Tags, "En çok 10 etiket, her biri en çok 30 karakter olabilir.");
            tags = null;
        }

        var card = new CreateCustomerCommand(cells.Text(Title), cells.Text(Contact), cells.Text(Email), cells.Text(Phone), tags?.Split(','));
        cells.Fail(Rules.Validate(card), field => field switch
        {
            "contactName" => Contact,
            "email" => Email,
            "phone" => Phone,
            "tags" => Tags,
            _ => Title,
        });
        return cells.IsWrong(Title) ? card with { Title = null } : card;
    }

    public string? Identity(CreateCustomerCommand row) => row.Title is null ? null : Customer.KeyOf(row.Title);

    public Task<IReadOnlySet<string>> KnownAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken) => customers.KnownKeysAsync(keys, cancellationToken);

    public Task PrepareAsync(IReadOnlyCollection<CreateCustomerCommand> rows, CancellationToken cancellationToken) => Task.CompletedTask;

    public void Check(CreateCustomerCommand row, RowCells cells)
    {
        // A card has no rule that depends on today or on another record.
    }

    public void FailRepeated(RowCells cells, int firstRow) => cells.Fail(Title, $"Bu unvan {firstRow}. satırda da var.");

    public Money? AmountOf(CreateCustomerCommand row) => null;

    public IReadOnlyList<string?> Show(CreateCustomerCommand row) =>
        [row.Title, row.ContactName, row.Email, row.Phone, string.Join(", ", CustomerTags.Normalize(row.Tags).Tags)];

    public Task AddAsync(IReadOnlyList<(CreateCustomerCommand Row, string Key)> rows, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        customers.Add(rows.Select(r => new Customer(
            Guid.CreateVersion7(now), caller.TenantId, r.Row.Title!.Trim(), r.Row.ContactName, r.Row.Email, r.Row.Phone, now, CustomerTags.Normalize(r.Row.Tags).Tags)));
        return Task.CompletedTask;
    }
}

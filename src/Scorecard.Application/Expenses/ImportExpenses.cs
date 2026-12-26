using System.Globalization;
using Mediator;
using Scorecard.Application.Common;
using Scorecard.Application.Common.Import;
using Scorecard.Domain.Common;
using Scorecard.Domain.Expenses;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Expenses;

/// <summary>Spec 0012, R-1: the file a user fills in.</summary>
[AllowRoles(Role.Owner, Role.Finance)]
public sealed record GetExpenseTemplateQuery : IQuery<Result<TemplateFile>>;

public sealed class GetExpenseTemplateQueryHandler(IWorkbookFiles files) : IQueryHandler<GetExpenseTemplateQuery, Result<TemplateFile>>
{
    public ValueTask<Result<TemplateFile>> Handle(GetExpenseTemplateQuery query, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Result<TemplateFile>.Ok(files.Write(ExpenseImport.Sheet)));
}

/// <summary>Spec 0012, R-2: the preview and, with <paramref name="Save"/>, the import of the same file.</summary>
[AllowRoles(Role.Owner, Role.Finance)]
public sealed record ImportExpensesCommand(byte[] File, bool Save) : ICommand<Result<ImportReport>>;

public sealed class ImportExpensesCommandHandler(ImportRun run, IExpenseImports expenses, ITenantContext caller, TimeProvider clock)
    : ICommandHandler<ImportExpensesCommand, Result<ImportReport>>
{
    public async ValueTask<Result<ImportReport>> Handle(ImportExpensesCommand command, CancellationToken cancellationToken) =>
        await run.RunAsync(new ExpenseImport(expenses, caller, clock), command.File, command.Save, cancellationToken).ConfigureAwait(false);
}

/// <summary>A row as it was written: the category's name is looked up later; null when its cell is wrong.</summary>
internal sealed record ExpenseRow(string? Category, ExpenseInput Input);

/// <summary>Spec 0012, R-9: expenses, one-time and monthly.</summary>
internal sealed class ExpenseImport(IExpenseImports expenses, ITenantContext caller, TimeProvider clock) : IImportKind<ExpenseRow>
{
    private const string Date = "Tarih";
    private const string Category = "Kategori";
    private const string Amount = "Tutar";
    private const string Description = "Açıklama";
    private const string Recurrence = "Tekrar";
    private const string LastMonth = "Son ay";
    private const string Once = "Yok";
    private const string Monthly = "Aylık";

    public static readonly SheetTemplate Sheet = new(
        "Giderler",
        "gider-sablonu.xlsx",
        [
            new SheetColumn(Date, true, ColumnFormat.Date, "Gün.ay.yıl. Aylık giderde ilk gün.", "01.12.2026"),
            new SheetColumn(Category, true, ColumnFormat.Text, "Giderler ekranındaki kategorilerden biri.", "Kira"),
            new SheetColumn(Amount, true, ColumnFormat.Amount, "KDV hariç tutar, kuruş yazılabilir.", "18.000,50"),
            new SheetColumn(Description, false, ColumnFormat.Text, "En çok 500 karakter.", "Ofis kirası"),
            new SheetColumn(Recurrence, false, ColumnFormat.Text, "Yok ya da Aylık. Boşsa Yok.", "Aylık"),
            new SheetColumn(LastMonth, false, ColumnFormat.Text, "Yalnız aylık giderde: ay.yıl. Boşsa gider sürer.", "06.2027"),
        ],
        ["Tarihi, kategorisi, tutarı ve açıklaması aynı olan ikinci bir gideri başka dosyayla yüklerseniz daha önce aktarılmış sayılır; ayırt eden bir açıklama yazın."]);

    /// <summary>Stands for the category while its name has not been looked up; it is never saved.</summary>
    private static readonly Guid Unresolved = Guid.AllBitsSet;

    private static readonly CreateExpenseCommandValidator Rules = new();

    private IReadOnlyDictionary<string, CategoryView> categories = new Dictionary<string, CategoryView>();

    public SheetTemplate Template => Sheet;

    public string Name => "expenses";

    public bool RepeatsAreRecords => true;

    public ExpenseRow Read(RowCells cells)
    {
        var category = cells.Text(Category);
        if (category is null)
        {
            cells.Fail(Category, "Kategori girin.");
        }
        else if (category.Length > ExpenseCategory.NameMaxLength)
        {
            cells.Fail(Category, "Kategori adı en çok 60 karakter olabilir.");
        }

        var input = new ExpenseInput(cells.Date(Date), Unresolved, cells.Amount(Amount), cells.Text(Description), ReadRecurrence(cells), cells.Month(LastMonth)?.ToString());
        cells.Fail(Rules.Validate(new CreateExpenseCommand(input)), ColumnOf);

        // The domain names one broken rule at a time: its cell steps aside and the others are looked at again.
        while (Expense.Check(ExpenseRules.Terms(WithoutWrong(input, cells))) is { } error)
        {
            cells.Fail(error, ColumnOf);
        }

        return new ExpenseRow(cells.IsWrong(Category) ? null : category, input);
    }

    public string? Identity(ExpenseRow row)
    {
        var terms = ExpenseRules.Terms(row.Input);
        return ImportKeys.Join(
            Iso(terms.Date), ExpenseCategory.KeyOf(row.Category!), terms.Amount.ToString(), terms.Description, terms.Recurrence.ToString(), terms.LastMonth?.ToString());
    }

    public Task<IReadOnlySet<string>> KnownAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken) => expenses.KnownKeysAsync(keys, cancellationToken);

    public async Task PrepareAsync(IReadOnlyCollection<ExpenseRow> rows, CancellationToken cancellationToken) =>
        categories = await expenses.CategoriesAsync([.. rows.Select(r => r.Category).OfType<string>().Select(ExpenseCategory.KeyOf).Distinct(StringComparer.Ordinal)], cancellationToken).ConfigureAwait(false);

    public void Check(ExpenseRow row, RowCells cells)
    {
        if (row.Category is not null && !categories.ContainsKey(ExpenseCategory.KeyOf(row.Category)))
        {
            cells.Fail(Category, "Bu adda kategori yok. Önce Giderler ekranında ekleyin ya da adı düzeltin.");
        }
    }

    public void FailRepeated(RowCells cells, int firstRow) => throw new InvalidOperationException("Two expenses that say the same are two expenses.");

    public Money? AmountOf(ExpenseRow row) => ExpenseRules.Terms(row.Input).Amount;

    public IReadOnlyList<string?> Show(ExpenseRow row)
    {
        var terms = ExpenseRules.Terms(row.Input);
        return [Iso(terms.Date), row.Category, terms.Amount.ToString(), terms.Description, terms.Recurrence == ExpenseRecurrence.Monthly ? Monthly : Once, terms.LastMonth?.ToString()];
    }

    public Task AddAsync(IReadOnlyList<(ExpenseRow Row, string Key)> rows, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var added = new List<Expense>(rows.Count);
        var events = new List<EventLogEntry>(rows.Count);
        foreach (var (row, key) in rows)
        {
            var category = categories[ExpenseCategory.KeyOf(row.Category!)];
            var (expense, error) = Expense.Create(Guid.CreateVersion7(now), caller.TenantId, ExpenseRules.Terms(row.Input with { CategoryId = category.Id }), now, key);
            if (expense is null)
            {
                throw new InvalidOperationException($"A checked row was refused: {error?.Code}.");
            }

            added.Add(expense);
            events.Add(ExpenseRules.Event(caller.TenantId, expense.Id, "Expense", "expense.added", null, ExpenseRules.Describe(expense, category.Name), caller.UserId, now));
        }

        expenses.Add(added, events);
        return Task.CompletedTask;
    }

    /// <summary>Each wrong cell with a value that breaks no rule; the first possible day comes before every last month.</summary>
    private static ExpenseInput WithoutWrong(ExpenseInput input, RowCells cells) => input with
    {
        Date = cells.IsWrong(Date) ? new DateOnly(Expense.FirstYear, 1, 1) : input.Date,
        Amount = cells.IsWrong(Amount) ? "1" : input.Amount,
        Description = cells.IsWrong(Description) ? null : input.Description,
        LastMonth = cells.IsWrong(LastMonth) || cells.IsWrong(Recurrence) ? null : input.LastMonth,
    };

    private static ExpenseRecurrence? ReadRecurrence(RowCells cells)
    {
        var text = cells.Text(Recurrence);
        if (text is null || TurkishText.Fold(text) == TurkishText.Fold(Once))
        {
            return ExpenseRecurrence.None;
        }

        if (TurkishText.Fold(text) != TurkishText.Fold(Monthly))
        {
            cells.Fail(Recurrence, "Yok ya da Aylık yazın.");
        }

        return ExpenseRecurrence.Monthly;
    }

    private static string ColumnOf(string field) => field switch
    {
        "date" => Date,
        "categoryId" => Category,
        "amount" => Amount,
        "description" => Description,
        "recurrence" => Recurrence,
        "lastMonth" => LastMonth,
        _ => throw new ArgumentOutOfRangeException(nameof(field), field, "No column takes this field."),
    };

    private static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}

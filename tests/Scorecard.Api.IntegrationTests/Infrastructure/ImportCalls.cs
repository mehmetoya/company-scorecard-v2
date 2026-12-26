using System.Net.Http.Headers;
using System.Net.Http.Json;
using ClosedXML.Excel;

namespace Scorecard.Api.IntegrationTests.Infrastructure;

internal sealed record ImportErrorDto(int Row, string Column, string Header, string Value, string Message);

internal sealed record ImportRowDto(int Row, IReadOnlyList<string?> Cells, bool Skipped);

internal sealed record ImportReportDto(
    bool Saved, int RowCount, int NewCount, int SkippedCount, IReadOnlyList<int> SkippedRows, string? NewTotal, IReadOnlyList<string> IgnoredColumns,
    int ErrorCount, IReadOnlyList<ImportErrorDto> Errors, IReadOnlyList<ImportRowDto> Rows)
{
    public (int New, int Skipped, int Errors) Counts => (NewCount, SkippedCount, ErrorCount);
}

/// <summary>Files and calls for the spec 0012 suites. ClosedXML writes the files, the API reads them with its own reader.</summary>
internal static class ImportCalls
{
    public static readonly string[] CustomerHeaders = ["Unvan", "İletişim kişisi", "E-posta", "Telefon", "Etiketler"];
    public static readonly string[] QuoteHeaders = ["Müşteri", "Teklif başlığı", "Tutar", "Geçerlilik tarihi", "Gönderim tarihi", "Sorumlu e-postası", "Kapsam notu"];
    public static readonly string[] ExpenseHeaders = ["Tarih", "Kategori", "Tutar", "Açıklama", "Tekrar", "Son ay"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static byte[] Customers(params object?[][] rows) => Workbook("Müşteriler", CustomerHeaders, rows);

    public static byte[] Quotes(params object?[][] rows) => Workbook("Açık teklifler", QuoteHeaders, rows);

    public static byte[] Expenses(params object?[][] rows) => Workbook("Giderler", ExpenseHeaders, rows);

    /// <summary>A text is a text cell, a DateTime a date cell, a number a number cell; a text that starts with "=" is a formula.</summary>
    public static byte[] Workbook(string sheet, string[] headers, params object?[][] rows)
    {
        using var workbook = new XLWorkbook();
        var data = workbook.AddWorksheet(sheet);
        for (var i = 0; i < headers.Length; i++)
        {
            data.Cell(1, i + 1).SetValue(headers[i]);
        }

        Fill(data, rows);
        return Bytes(workbook);
    }

    /// <summary>The downloaded template with rows typed into it, as a user would.</summary>
    public static byte[] FillIn(byte[] template, params object?[][] rows)
    {
        using var stream = new MemoryStream(template);
        using var workbook = new XLWorkbook(stream);
        Fill(workbook.Worksheet(1), rows);
        return Bytes(workbook);
    }

    public static byte[] Bytes(XLWorkbook workbook)
    {
        using var file = new MemoryStream();
        workbook.SaveAs(file);
        return file.ToArray();
    }

    public static async Task<byte[]> TemplateAsync(this HttpClient client, string kind) =>
        await client.GetByteArrayAsync($"/api/import/{kind}/template", Ct);

    public static Task<HttpResponseMessage> PostFileAsync(this HttpClient client, string path, byte[] file)
    {
        var content = new ByteArrayContent(file);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        return client.PostAsync(new Uri("/api/import/" + path, UriKind.Relative), content, Ct);
    }

    public static async Task<ImportReportDto> PreviewAsync(this HttpClient client, string kind, byte[] file) =>
        await (await client.PostFileAsync(kind + "/preview", file)).ReadReportAsync();

    public static async Task<ImportReportDto> ImportAsync(this HttpClient client, string kind, byte[] file) =>
        await (await client.PostFileAsync(kind, file)).ReadReportAsync();

    public static async Task<ImportReportDto> ReadReportAsync(this HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(Ct)}");
        return (await response.Content.ReadFromJsonAsync<ImportReportDto>(QuoteCalls.Json, Ct))!;
    }

    private static void Fill(IXLWorksheet data, object?[][] rows)
    {
        for (var r = 0; r < rows.Length; r++)
        {
            for (var c = 0; c < rows[r].Length; c++)
            {
                var cell = data.Cell(r + 2, c + 1);
                switch (rows[r][c])
                {
                    case null:
                        break;
                    case string text when text.StartsWith('='):
                        cell.FormulaA1 = text[1..];
                        break;
                    case string text:
                        cell.SetValue(text);
                        break;
                    case DateTime date:
                        cell.SetValue(date);
                        break;
                    case bool flag:
                        cell.SetValue(flag);
                        break;
                    case { } number:
                        cell.SetValue(Convert.ToDouble(number, System.Globalization.CultureInfo.InvariantCulture));
                        break;
                }
            }
        }
    }
}

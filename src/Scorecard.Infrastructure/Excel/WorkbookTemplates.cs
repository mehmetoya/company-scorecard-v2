using ClosedXML.Excel;
using Scorecard.Application.Common.Import;

namespace Scorecard.Infrastructure.Excel;

/// <summary>Writes the template a user fills in (spec 0012, R-1): the headers, and a second sheet that explains them.</summary>
internal static class WorkbookTemplates
{
    private const string HelpSheet = "Açıklama";

    public static byte[] Write(SheetTemplate template)
    {
        using var workbook = new XLWorkbook();
        var data = workbook.AddWorksheet(template.SheetName);
        for (var i = 0; i < template.Columns.Count; i++)
        {
            // The whole column is prepared, so Excel keeps "0312…" and "06.2027" as they are typed (plan 0012, R-7).
            var column = data.Column(i + 1);
            column.Width = 24;
            column.Style.NumberFormat.Format = template.Columns[i].Format switch
            {
                ColumnFormat.Date => "dd.MM.yyyy",
                ColumnFormat.Amount => "#,##0.00",
                _ => "@",
            };
            data.Cell(1, i + 1).SetValue(template.Columns[i].Header);
        }

        Header(data.Range(1, 1, 1, template.Columns.Count));
        data.SheetView.FreezeRows(1);
        Explain(workbook.AddWorksheet(HelpSheet), template);

        using var file = new MemoryStream();
        workbook.SaveAs(file);
        return file.ToArray();
    }

    private static void Explain(IXLWorksheet help, SheetTemplate template)
    {
        string[] headers = ["Sütun", "Zorunlu", "Ne yazılır", "Örnek"];
        for (var i = 0; i < headers.Length; i++)
        {
            help.Cell(1, i + 1).SetValue(headers[i]);
        }

        Header(help.Range(1, 1, 1, headers.Length));
        var row = 2;
        foreach (var column in template.Columns)
        {
            help.Cell(row, 1).SetValue(column.Header);
            help.Cell(row, 2).SetValue(column.Required ? "Evet" : "Hayır");
            help.Cell(row, 3).SetValue(column.Help);
            help.Cell(row, 4).SetValue(column.Example);
            row++;
        }

        string[] notes =
        [
            .. template.Notes,
            $"Kayıtları \"{template.SheetName}\" sayfasına, başlık satırının altına yazın. Başlıkları değiştirmeyin.",
            "Formül kullanmayın; değerin kendisini yazın.",
            "Bir dosyada en çok 5.000 satır olabilir. Dosya en çok 5 MB olabilir.",
        ];
        row++;
        foreach (var note in notes)
        {
            help.Cell(row, 1).SetValue(note);
            row++;
        }

        // Fixed widths: fitting them to the text needs the server's fonts.
        help.Column(1).Width = 24;
        help.Column(2).Width = 10;
        help.Column(3).Width = 80;
        help.Column(4).Width = 26;
    }

    private static void Header(IXLRange range)
    {
        range.Style.NumberFormat.Format = "@";
        range.Style.Font.Bold = true;
        range.Style.Fill.BackgroundColor = XLColor.FromHtml("#E2E8F0");
    }
}

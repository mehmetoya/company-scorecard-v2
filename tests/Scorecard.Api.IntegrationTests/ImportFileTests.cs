using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using ClosedXML.Excel;
using Scorecard.Api.IntegrationTests.Infrastructure;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0012 AC-1, AC-4 and AC-5: templates, and what files are read or refused.</summary>
[Trait("Category", "Integration")]
public sealed class ImportFileTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private const string Broken = "Dosya bozuk ya da tanınmayan bir biçimde. Excel'de açıp .xlsx olarak yeniden kaydedin.";
    private const string NotAWorkbook = "Yalnız .xlsx dosyası yüklenebilir. Excel'de \"Farklı kaydet\" ile .xlsx seçin.";
    private const string TooMuch = "Dosyanın içeriği çok büyük. Yalnız şablondaki sütunları bırakıp yeniden yükleyin.";
    private const string TooLongText = "Dosyada çok uzun bir metin var. Yalnız şablondaki sütunları bırakıp yeniden yükleyin.";
    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Relations = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string WorkbookType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task EveryTemplate_FilledIn_IsRead_AndExplainsItsColumns()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        (string Kind, string[] Headers, object?[] Row)[] kinds =
        [
            ("customers", ImportCalls.CustomerHeaders, ["Şablon Müşterisi", "Ece", "ece@sablon.example", "0312 555 01 01", "bayi"]),
            ("quotes", ImportCalls.QuoteHeaders, ["Vega Lojistik", "Şablon teklifi", 480000, new DateTime(2027, 1, 15), new DateTime(2026, 12, 2), null, "Not"]),
            ("expenses", ImportCalls.ExpenseHeaders, [new DateTime(2026, 12, 1), "Kira", 18000.5, "Şablon gideri", "Aylık", "06.2027"]),
        ];

        foreach (var (kind, headers, row) in kinds)
        {
            var template = await owner.TemplateAsync(kind);
            using var stream = new MemoryStream(template);
            using var workbook = new XLWorkbook(stream);
            Assert.Equal(headers, workbook.Worksheet(1).Row(1).CellsUsed().Select(c => c.GetString()));
            var help = workbook.Worksheet("Açıklama");
            Assert.Equal(headers, Enumerable.Range(2, headers.Length).Select(r => help.Cell(r, 1).GetString()));
            Assert.All(Enumerable.Range(2, headers.Length), r => Assert.False(string.IsNullOrWhiteSpace(help.Cell(r, 3).GetString())));

            // Untouched, it has nothing to import; filled in, it is read without an error.
            Assert.StartsWith("Dosyada aktarılacak satır yok", await RefusalAsync(owner, kind, template), StringComparison.Ordinal);
            var preview = await owner.PreviewAsync(kind, ImportCalls.FillIn(template, row));
            Assert.Empty(preview.Errors);
            Assert.Equal((1, 0, 0), preview.Counts);
        }
    }

    [Fact]
    public async Task Formula_IsTextInTextColumn_AndAnErrorInAmountOrDate()
    {
        var finance = await api.SignedInClientAsync(Seed.BoreasFinance);
        // As Excel fills a formula down: the second cell names the shared formula but does not hold its text.
        var shared = Workbook(
            Cells("Tarih", "Kategori", "Tutar", "Açıklama", "Tekrar", "Son ay")
            + """<row r="2"><c r="A2" t="str"><v>01.12.2026</v></c><c r="B2" t="str"><v>Kira</v></c><c r="C2"><v>5</v></c><c r="D2" t="str"><f t="shared" ref="D2:D3" si="0">B2</f><v>Kira</v></c></row>"""
            + """<row r="3"><c r="A3" t="str"><v>01.12.2026</v></c><c r="B3" t="str"><v>Kira</v></c><c r="C3"><v>5</v></c><c r="D3" t="str"><f t="shared" si="0"/><v>Kira</v></c></row>""");

        var inText = await finance.PreviewAsync("expenses", ImportCalls.Expenses(["01.12.2026", "Kira", "5", "=HYPERLINK(\"http://kotu.example\",\"tıkla\")"]));
        var inValues = await finance.PreviewAsync("expenses", ImportCalls.Expenses(["=TODAY()", "Kira", "=1+1"]));
        var filledDown = await finance.PreviewAsync("expenses", shared);

        Assert.Equal("=HYPERLINK(\"http://kotu.example\",\"tıkla\")", inText.Rows[0].Cells[3]);
        const string NoFormula = "Formül kabul edilmez; hücreye değeri yazın.";
        Assert.Equal([("A", "=TODAY()", NoFormula), ("C", "=1+1", NoFormula)], inValues.Errors.Select(e => (e.Column, e.Value, e.Message)));
        Assert.Equal([(3, "D", NoFormula)], filledDown.Errors.Select(e => (e.Row, e.Column, e.Message)));
    }

    [Fact]
    public async Task FiveThousandRows_AreAccepted_OneMoreIsRefused()
    {
        var owner = await api.SignedInClientAsync(Seed.KuzeyOwner);
        object?[][] rows = [.. Enumerable.Range(1, 5001).Select(i => new object?[] { "Vega Lojistik", $"Teklif {i}", "100", "15.01.2027", i % 2 == 0 ? "02.12.2026" : null })];

        var most = await owner.ImportAsync("quotes", ImportCalls.Quotes(rows[..5000]));

        Assert.True(most.Saved);
        Assert.Equal((5000, 0, 0), most.Counts);
        Assert.Equal((100, "500000.00"), (most.Rows.Count, most.NewTotal));
        Assert.Equal("Dosyada 5.000'den fazla satır var. Dosyayı bölüp parça parça yükleyin.", await RefusalAsync(owner, "quotes", ImportCalls.Quotes(rows)));
    }

    [Fact]
    public async Task MoreThan200Errors_ShowsTheFirst200AndTheCount()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);

        var report = await owner.PreviewAsync("quotes", ImportCalls.Quotes([.. Enumerable.Range(1, 60).Select(_ => new object?[] { null, null, null, null, null, null, new string('n', 300) })]));

        Assert.Equal((240, 200), (report.ErrorCount, report.Errors.Count));
        Assert.Equal((2, 51), (report.Errors[0].Row, report.Errors[^1].Row));
        var longValue = await owner.PreviewAsync("quotes", ImportCalls.Quotes(["Vega Lojistik", new string('b', 300), "1", "15.01.2027"]));
        Assert.Equal(new string('b', 100) + "…", longValue.Errors.Single().Value);
    }

    [Fact]
    public async Task HugeText_InEveryRow_IsOneErrorPerCell()
    {
        // B-51: one text of 32.767 characters, named by every cell of 5.000 rows, went through every rule of its field.
        const string TooLong = "Hücredeki metin çok uzun.";
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var rows = string.Concat(Enumerable.Range(2, 5000).Select(r =>
            $"<row r=\"{r}\">" + string.Concat("ABCDEFG".Select(c => $"<c r=\"{c}{r}\" t=\"s\"><v>0</v></c>")) + "</row>"));

        foreach (var text in new[] { new string('n', 32_767), "a" + new string(' ', 32_765) + "a" })
        {
            var report = await owner.PreviewAsync("quotes", Workbook(Cells(ImportCalls.QuoteHeaders) + rows, texts: $"<si><t xml:space=\"preserve\">{text}</t></si>"));

            Assert.Equal(35_000, report.ErrorCount);
            Assert.All(report.Errors, e => Assert.Equal(TooLong, e.Message));
        }

        // A text that is only too long for its field still hears the field's own rule; spaces alone are a blank cell.
        var note = await owner.PreviewAsync("quotes", ImportCalls.Quotes(["Vega Lojistik", "Başlık", "1", "15.01.2027", null, null, new string('n', 2001)]));
        Assert.Contains("2000", note.Errors.Single().Message, StringComparison.Ordinal);
        var blank = await owner.PreviewAsync("quotes", Workbook(
            Cells(ImportCalls.QuoteHeaders) + """<row r="2"><c r="A2" t="inlineStr"><is><t>Vega Lojistik</t></is></c><c r="G2" t="s"><v>0</v></c></row>""",
            texts: "<si><t xml:space=\"preserve\">" + new string(' ', 32_767) + "</t></si>"));
        Assert.DoesNotContain(blank.Errors, e => e.Column == "G");
    }

    [Fact]
    public async Task Columns_AreFoundByHeader_AMissingOneIsRefused()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);

        // Moved, in other case, with a column of the user's own between them.
        var moved = await owner.PreviewAsync("customers", ImportCalls.Workbook(
            "Sayfa1", ["Notlarım", "ETİKETLER", "unvan", "Telefon", "E-posta", "İletişim kişisi"], ["gizli", "bayi", "Taşınan", "1", "yanlış", "Ece"]));
        var missing = await RefusalAsync(owner, "customers", ImportCalls.Workbook("Müşteriler", ["Unvan", "Telefon"], ["A", "1"]));
        var twice = await RefusalAsync(owner, "customers", ImportCalls.Workbook("Müşteriler", [.. ImportCalls.CustomerHeaders, "unvan"], ["A"]));
        var many = await RefusalAsync(owner, "customers", ImportCalls.Workbook("Müşteriler", [.. ImportCalls.CustomerHeaders, .. Enumerable.Range(1, 96).Select(i => $"s{i}")], ["A"]));

        Assert.Equal(["Notlarım"], moved.IgnoredColumns);
        Assert.Equal([new ImportErrorDto(2, "E", "E-posta", "yanlış", "Geçerli bir e-posta girin.")], moved.Errors);
        Assert.Equal("\"İletişim kişisi\" sütunu bulunamadı. Şablondaki başlıkları değiştirmeden kullanın.", missing);
        Assert.Equal("\"Unvan\" sütunu birden fazla. Yalnız birini bırakın.", twice);
        Assert.StartsWith("İlk satırda çok fazla sütun var", many, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TooLarge_WrongType_Broken_OrBomb_IsRefusedAs400()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var good = ImportCalls.Customers(["Ilgaz Mobilya"]);
        var header = Cells(ImportCalls.CustomerHeaders);
        var row = """<row r="2"><c r="A2" t="s"><v>0</v></c></row>""";
        var zeros = new string('0', 30 * 1024 * 1024);

        (string Name, byte[] File, string Message)[] refused =
        [
            ("empty", [], "Dosya boş. Doldurduğunuz .xlsx dosyasını seçin."),
            ("too large", new byte[(5 * 1024 * 1024) + 1], "Dosya 5 MB'tan büyük. Dosyayı bölüp parça parça yükleyin."),
            ("csv", Encoding.UTF8.GetBytes("Unvan;Telefon"), NotAWorkbook),
            ("old .xls", [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 0, 0], "Dosya eski Excel biçiminde (.xls) ya da parolalı. Parolasız .xlsx olarak kaydedip yeniden yükleyin."),
            ("cut in half", good[..(good.Length / 2)], Broken),
            ("another zip", Zip(("okuma.txt", "merhaba")), NotAWorkbook),
            ("macros", Workbook(header, type: "application/vnd.ms-excel.sheet.macroEnabled.main+xml"), NotAWorkbook),
            ("bad xml", Workbook(header + "<row r='2'><c>"), Broken),
            ("dtd", Workbook(header, prolog: "<!DOCTYPE x [<!ENTITY a \"aaaaaaaaaa\">]>"), Broken),
            ("rows out of order", Workbook(header + """<row r="5"/><row r="4"/>"""), Broken),
            ("a text that is not there", Workbook(header + """<row r="2"><c r="A2" t="s"><v>7</v></c></row>"""), Broken),
            ("nested deeply", Workbook(header + string.Concat(Enumerable.Repeat("<x>", 5000)) + string.Concat(Enumerable.Repeat("</x>", 5000))), Broken),
            ("bomb in a shared text", Workbook(header + row, texts: "<si><t>" + zeros + "</t></si>"), TooMuch),
            ("bomb of small texts", Workbook(header + row, texts: string.Concat(Enumerable.Repeat("<si><t>0</t></si>", 2_000_000))), TooMuch),
            ("bomb beside the cells", Workbook(header + row + "<!--" + zeros + "-->", texts: "<si><t>A</t></si>"), TooMuch),
            ("one giant text", Workbook(header + row, texts: "<si><t>" + zeros[..40_000] + "</t></si>"), TooLongText),
            ("a giant text in pieces", Workbook(header + row, texts: "<si>" + string.Concat(Enumerable.Repeat("<r><t>" + zeros[..1000] + "</t></r>", 40)) + "</si>"), TooLongText),
            ("too many parts", Zip([.. Enumerable.Range(0, 1001).Select(i => ($"p{i}.xml", "<a/>"))]), TooMuch),
            ("1904 dates", Workbook(header, properties: "<workbookPr date1904=\"1\"/>"), "Dosya 1904 tarih sistemini kullanıyor. Verileri indirdiğiniz şablona kopyalayıp yeniden yükleyin."),
        ];

        foreach (var (name, file, message) in refused)
        {
            Assert.Equal((name, message), (name, await RefusalAsync(owner, "customers", file)));
        }
    }

    [Fact]
    public async Task HiddenSheet_SpacesAndEscapes_AreReadAsExcelShowsThem()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        using var workbook = new XLWorkbook();
        var hidden = workbook.AddWorksheet("Gizli");
        hidden.Visibility = XLWorksheetVisibility.Hidden;
        hidden.Cell(1, 1).SetValue("Unvan");
        var data = workbook.AddWorksheet("Liste");
        for (var i = 0; i < ImportCalls.CustomerHeaders.Length; i++)
        {
            // The header does not have to be in the first row, and blank rows do not count.
            data.Cell(3, i + 1).SetValue(ImportCalls.CustomerHeaders[i]);
        }

        data.Cell(6, 1).SetValue("  Boşluklu A.Ş.  ");
        data.Cell(9, 1).SetValue(true);

        var report = await owner.PreviewAsync("customers", ImportCalls.Bytes(workbook));
        var rich = await owner.PreviewAsync("customers", Workbook(
            Cells(ImportCalls.CustomerHeaders) + """<row r="2"><c r="A2" t="s"><v>0</v></c></row>""", texts: "<si><r><t>Iki</t></r><r><t xml:space=\"preserve\"> par_x0041_a</t></r><rPh><t>yok</t></rPh></si>"));

        Assert.Equal((2, 9), (report.RowCount, report.Errors.Single().Row));
        Assert.Equal(("DOĞRU", "Hücredeki değer okunamadı; metin olarak yazın."), (report.Errors[0].Value, report.Errors[0].Message));
        Assert.Equal("Iki parAa", rich.Rows[0].Cells[0]);
    }

    [Fact]
    public async Task PartlyFormattedText_IsReadWhole()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        using var workbook = new XLWorkbook();
        var data = workbook.AddWorksheet("Müşteriler");
        for (var i = 0; i < ImportCalls.CustomerHeaders.Length; i++)
        {
            data.Cell(1, i + 1).SetValue(ImportCalls.CustomerHeaders[i]);
        }

        data.Cell(2, 1).GetRichText().AddText("Yarısı ");
        data.Cell(2, 1).GetRichText().AddText("Kalın").SetBold();
        data.Cell(3, 1).GetRichText().AddText("Tamamı Kalın").SetBold();
        data.Cell(4, 1).SetValue("Düz Unvan");
        data.Cell(4, 2).GetRichText().AddText("Ece ").SetBold();
        data.Cell(4, 2).GetRichText().AddText("Kaya").SetItalic();
        const string Bold = "<rPr><b/><sz val=\"11\"/></rPr>";
        var inline = Workbook(Cells(ImportCalls.CustomerHeaders)
            + $"<row r=\"2\"><c r=\"A2\" t=\"inlineStr\"><is><r><t xml:space=\"preserve\">Bir </t></r><r>{Bold}<t>İki</t></r></is></c><c r=\"B2\" t=\"inlineStr\"><is/></c><c r=\"C2\"/><c r=\"D2\" t=\"inlineStr\"><is><t>0312</t></is></c></row>");

        var shared = await owner.PreviewAsync("customers", ImportCalls.Bytes(workbook));
        var inCell = await owner.PreviewAsync("customers", inline);

        Assert.Empty(shared.Errors);
        Assert.Equal(["Yarısı Kalın", "Tamamı Kalın", "Düz Unvan"], shared.Rows.Select(r => r.Cells[0]));
        Assert.Equal("Ece Kaya", shared.Rows[2].Cells[1]);
        Assert.Equal(["Bir İki", null, null, "0312"], inCell.Rows.Single().Cells.Take(4));
    }

    [Theory]
    [InlineData("_x0000_")]
    [InlineData("_xD800_")]
    [InlineData("_xDC00_")]
    public async Task CharacterTheDatabaseCannotKeep_IsAnErrorOfItsCell(string escaped)
    {
        const string Message = "Hücrede geçersiz bir karakter var; metni silip yeniden yazın.";
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        (string Kind, string[] Headers, string[] Row, int[] Texts)[] kinds =
        [
            ("customers", ImportCalls.CustomerHeaders, ["Unvan", "Ece", "ece@a.example", "0312", "bayi"], [0, 1, 2, 3, 4]),
            ("quotes", ImportCalls.QuoteHeaders, ["Vega Lojistik", "Başlık", "100", "15.01.2027", "", "asli@boreas.test", "Not"], [0, 1, 5, 6]),
            ("expenses", ImportCalls.ExpenseHeaders, ["01.12.2026", "Kira", "5", "Ofis", "Aylık", "06.2027"], [1, 3, 4]),
        ];

        foreach (var (kind, headers, row, texts) in kinds)
        {
            foreach (var place in texts)
            {
                var cells = string.Concat(row.Select((v, i) => $"<c r=\"{(char)('A' + i)}2\" t=\"inlineStr\"><is><t>{v}{(i == place ? escaped : string.Empty)}</t></is></c>"));

                var report = await owner.PreviewAsync(kind, Workbook(Cells(headers) + "<row r=\"2\">" + cells + "</row>"));

                Assert.Equal((kind, headers[place], Message), (kind, report.Errors.Single().Header, report.Errors.Single().Message));
            }
        }
    }

    private static async Task<string> RefusalAsync(HttpClient client, string kind, byte[] file)
    {
        var response = await client.PostFileAsync(kind + "/preview", file);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        return (await response.FieldErrorsAsync())["file"].Single();
    }

    /// <summary>A header row as inline texts.</summary>
    private static string Cells(params string[] headers) =>
        "<row r=\"1\">" + string.Concat(headers.Select((h, i) => string.Create(CultureInfo.InvariantCulture, $"<c r=\"{(char)('A' + i)}1\" t=\"inlineStr\"><is><t>{h}</t></is></c>"))) + "</row>";

    /// <summary>A workbook written by hand, for what ClosedXML would not write.</summary>
    private static byte[] Workbook(string rows, string type = WorkbookType, string? texts = null, string properties = "", string prolog = "") => Zip(
        ("[Content_Types].xml", $"<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Override PartName=\"/xl/workbook.xml\" ContentType=\"{type}\"/></Types>"),
        ("_rels/.rels", $"<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"r1\" Type=\"{Relations}/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>"),
        ("xl/workbook.xml", $"<workbook xmlns=\"{Main}\" xmlns:r=\"{Relations}\">{properties}<sheets><sheet name=\"S\" sheetId=\"1\" r:id=\"r1\"/></sheets></workbook>"),
        ("xl/_rels/workbook.xml.rels", $"<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"r1\" Type=\"{Relations}/worksheet\" Target=\"worksheets/sheet1.xml\"/><Relationship Id=\"r2\" Type=\"{Relations}/sharedStrings\" Target=\"sharedStrings.xml\"/></Relationships>"),
        ("xl/sharedStrings.xml", $"<sst xmlns=\"{Main}\">{texts}</sst>"),
        ("xl/worksheets/sheet1.xml", $"{prolog}<worksheet xmlns=\"{Main}\"><sheetData>{rows}</sheetData></worksheet>"));

    private static byte[] Zip(params (string Name, string Text)[] parts)
    {
        using var file = new MemoryStream();
        using (var archive = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, text) in parts)
            {
                using var writer = new StreamWriter(archive.CreateEntry(name).Open());
                writer.Write(text);
            }
        }

        return file.ToArray();
    }
}

namespace Scorecard.Application.Common.Import;

/// <summary>Reads and writes .xlsx files (docs/security.md, Excel import). The file is untrusted input.</summary>
public interface IWorkbookFiles
{
    /// <summary>The sheet's rows, or why the file itself is refused: a field error on "file".</summary>
    Result<Sheet> Read(byte[] file, SheetTemplate expected);

    TemplateFile Write(SheetTemplate expected);
}

public static class ImportLimits
{
    public const int FileBytes = 5 * 1024 * 1024;
    public const int DataRows = 5000;

    /// <summary>The errors one answer names; the count covers all of them (plan 0012, R-9).</summary>
    public const int ShownErrors = 200;

    public const int ShownRows = 100;

    public const int ShownValueLength = 100;

    /// <summary>Twice the longest field. A longer text is refused before any rule reads it (B-51).</summary>
    public const int CellTextLength = 4000;
}

public static class ImportErrors
{
    public static readonly AppError Changed = new(ErrorKind.Conflict, "import_changed", "Kayıtlar bu arada değişti; dosyayı yeniden önizleyin.");

    public static AppError File(string message) =>
        new(ErrorKind.Validation, "validation", "Dosya okunmadı.", new Dictionary<string, string[]>(StringComparer.Ordinal) { ["file"] = [message] });
}

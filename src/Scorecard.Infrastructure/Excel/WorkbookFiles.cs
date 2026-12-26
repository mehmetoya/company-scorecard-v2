using System.Xml;
using Scorecard.Application.Common;
using Scorecard.Application.Common.Import;

namespace Scorecard.Infrastructure.Excel;

/// <summary>An unreadable file is the user's problem, never a server error (spec 0012, AC-5).</summary>
internal sealed class WorkbookFiles : IWorkbookFiles
{
    public Result<Sheet> Read(byte[] file, SheetTemplate expected)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (file.Length == 0)
        {
            return Result<Sheet>.Fail(ImportErrors.File("Dosya boş. Doldurduğunuz .xlsx dosyasını seçin."));
        }

        if (file.Length > ImportLimits.FileBytes)
        {
            return Result<Sheet>.Fail(ImportErrors.File("Dosya 5 MB'tan büyük. Dosyayı bölüp parça parça yükleyin."));
        }

        try
        {
            return Result<Sheet>.Ok(WorkbookReader.Read(file, expected));
        }
        catch (RefusedFileException refused)
        {
            return Result<Sheet>.Fail(ImportErrors.File(refused.Message));
        }
        catch (Exception e) when (e is InvalidDataException or XmlException or IOException or NotSupportedException or FormatException or OverflowException or ArgumentException)
        {
            // What the framework says about untrusted bytes: a broken archive, an entry it cannot unpack, bad XML.
            return Result<Sheet>.Fail(ImportErrors.File(WorkbookPackage.Broken().Message));
        }
    }

    public TemplateFile Write(SheetTemplate expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        return new TemplateFile(expected.FileName, WorkbookTemplates.Write(expected));
    }
}

using System.IO.Compression;
using System.Text;
using System.Xml;

namespace Scorecard.Infrastructure.Excel;

/// <summary>The file is not one we read; the message is for the user.</summary>
internal sealed class RefusedFileException(string message) : Exception(message);

/// <summary>
/// The parts of an untrusted .xlsx, read as streams (plan 0012, R-1/R-2). Nothing recurses and nothing is
/// loaded whole: a nesting depth, the bytes really unpacked and the length of a text all have a limit, so a
/// small file cannot grow into gigabytes or take the process down.
/// </summary>
internal sealed class WorkbookPackage : IDisposable
{
    /// <summary>Excel's own limit for the text of a cell; formulas are shorter still.</summary>
    public const int MaxTextLength = 32_767;

    private const long MaxUnpackedBytes = 25 * 1024 * 1024;
    private const int MaxParts = 1000;
    private const int MaxDepth = 64;

    private const string WorkbookType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";

    private static readonly byte[] ZipStart = [0x50, 0x4B, 0x03, 0x04];
    private static readonly byte[] OleStart = [0xD0, 0xCF, 0x11, 0xE0];

    private readonly ZipArchive archive;
    private long unpacked;

    private WorkbookPackage(ZipArchive archive) => this.archive = archive;

    public static WorkbookPackage Open(byte[] file)
    {
        if (file.AsSpan().StartsWith(OleStart))
        {
            throw new RefusedFileException("Dosya eski Excel biçiminde (.xls) ya da parolalı. Parolasız .xlsx olarak kaydedip yeniden yükleyin.");
        }

        if (!file.AsSpan().StartsWith(ZipStart))
        {
            throw NotAWorkbook();
        }

        var package = new WorkbookPackage(new ZipArchive(new MemoryStream(file, writable: false), ZipArchiveMode.Read));
        if (package.archive.Entries.Count > MaxParts)
        {
            package.Dispose();
            throw TooMuch();
        }

        return package;
    }

    public static RefusedFileException NotAWorkbook() => new("Yalnız .xlsx dosyası yüklenebilir. Excel'de \"Farklı kaydet\" ile .xlsx seçin.");

    public static RefusedFileException Broken() => new("Dosya bozuk ya da tanınmayan bir biçimde. Excel'de açıp .xlsx olarak yeniden kaydedin.");

    public static RefusedFileException TooMuch() => new("Dosyanın içeriği çok büyük. Yalnız şablondaki sütunları bırakıp yeniden yükleyin.");

    public static RefusedFileException TooLongText() => new("Dosyada çok uzun bir metin var. Yalnız şablondaki sütunları bırakıp yeniden yükleyin.");

    /// <summary>The workbook part, when the file says it is a plain workbook: no macros, no template.</summary>
    public string FindWorkbook()
    {
        var target = Relations(string.Empty).FirstOrDefault(r => r.Type.EndsWith("/officeDocument", StringComparison.Ordinal))?.Target ?? throw NotAWorkbook();
        using var types = OpenPart("[Content_Types].xml") ?? throw NotAWorkbook();
        string? byExtension = null;
        string? own = null;
        while (types.Next())
        {
            // A part's type is its own, or that of its extension; ClosedXML writes the workbook's the second way.
            if (types.IsStart("Override") && string.Equals(types.Attribute("PartName")?.TrimStart('/'), target, StringComparison.OrdinalIgnoreCase))
            {
                own = types.Attribute("ContentType");
            }
            else if (types.IsStart("Default") && target.EndsWith("." + types.Attribute("Extension"), StringComparison.OrdinalIgnoreCase))
            {
                byExtension = types.Attribute("ContentType");
            }
        }

        return (own ?? byExtension) == WorkbookType ? target : throw NotAWorkbook();
    }

    /// <summary>What a part refers to, by the package's own rule: a/b.xml → a/_rels/b.xml.rels.</summary>
    public IReadOnlyList<PartRelation> Relations(string part)
    {
        var folder = part.Contains('/', StringComparison.Ordinal) ? part[..(part.LastIndexOf('/') + 1)] : string.Empty;
        using var xml = OpenPart($"{folder}_rels/{part[folder.Length..]}.rels");
        var relations = new List<PartRelation>();
        while (xml?.Next() == true)
        {
            if (xml.IsStart("Relationship") && xml.Attribute("TargetMode") != "External"
                && xml.Attribute("Id") is { } id && xml.Attribute("Type") is { } type && xml.Attribute("Target") is { } target)
            {
                relations.Add(new PartRelation(id, type, target.StartsWith('/') ? target[1..] : folder + target));
            }
        }

        return relations;
    }

    /// <summary>Null when the package has no such part.</summary>
    public PartReader? OpenPart(string name) => archive.GetEntry(name) is { } entry ? new PartReader(new Counted(entry.Open(), this)) : null;

    public void Dispose() => archive.Dispose();

    internal sealed record PartRelation(string Id, string Type, string Target);

    /// <summary>Forward-only over one part; every step checks the depth.</summary>
    internal sealed class PartReader : IDisposable
    {
        private readonly XmlReader xml;

        public PartReader(Stream part) => xml = XmlReader.Create(part, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            CloseInput = true,
        });

        public int Depth => xml.Depth;

        public bool IsEmpty => xml.IsEmptyElement;

        public bool Next()
        {
            if (!xml.Read())
            {
                return false;
            }

            return xml.Depth <= MaxDepth ? true : throw Broken();
        }

        public bool IsStart(string name) => xml.NodeType == XmlNodeType.Element && xml.LocalName == name;

        public bool IsEnd(string name) => xml.NodeType == XmlNodeType.EndElement && xml.LocalName == name;

        /// <summary>By local name, so "r:id" is found under either of the format's two namespaces.</summary>
        public string? Attribute(string name)
        {
            string? value = null;
            for (var i = 0; i < xml.AttributeCount; i++)
            {
                xml.MoveToAttribute(i);
                if (xml.LocalName == name)
                {
                    value = xml.Value;
                }
            }

            xml.MoveToElement();
            return value;
        }

        /// <summary>The text inside the element the reader stands on; leaves the reader on its end.</summary>
        public string Text()
        {
            if (xml.IsEmptyElement)
            {
                return string.Empty;
            }

            var text = new StringBuilder();
            var depth = xml.Depth;
            while (Next() && xml.Depth > depth)
            {
                if (xml.NodeType is XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace)
                {
                    text.Append(xml.Value);
                    if (text.Length > MaxTextLength)
                    {
                        throw TooLongText();
                    }
                }
            }

            return text.ToString();
        }

        public void Dispose() => xml.Dispose();
    }

    /// <summary>Counts what is really unpacked, whatever the package's directory claims.</summary>
    private sealed class Counted(Stream inner, WorkbookPackage package) : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            var read = inner.Read(buffer);
            package.unpacked += read;
            return package.unpacked <= MaxUnpackedBytes ? read : throw TooMuch();
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}

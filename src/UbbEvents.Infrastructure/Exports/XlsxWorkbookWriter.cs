using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using UbbEvents.Application.Exports;

namespace UbbEvents.Infrastructure.Exports;

public sealed class XlsxWorkbookWriter : IWorkbookWriter
{
    public const int MaxCellLength = 32767;
    public const int MaxSheetNameLength = 31;

    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string PackageRelationships = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const int HeaderStyle = 1;
    private const int DateStyle = 2;
    private const int DateTimeStyle = 3;

    private static readonly XmlWriterSettings Settings = new() { Encoding = new UTF8Encoding(false) };

    public void Write(Workbook workbook, Stream output)
    {
        ArgumentNullException.ThrowIfNull(workbook);
        using var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
        var names = SheetNames(workbook.Sheets);

        Part(zip, "[Content_Types].xml", x => ContentTypes(x, workbook.Sheets.Count));
        Part(zip, "_rels/.rels", x => Rels(x, [("rId1", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument", "xl/workbook.xml")]));
        Part(zip, "xl/workbook.xml", x => WorkbookPart(x, names));
        Part(zip, "xl/_rels/workbook.xml.rels", x => Rels(x, [
            .. names.Select((_, i) => ($"rId{i + 1}", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet", $"worksheets/sheet{i + 1}.xml")),
            ($"rId{names.Count + 1}", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles", "styles.xml")]));
        Part(zip, "xl/styles.xml", Styles);
        for (var i = 0; i < workbook.Sheets.Count; i++)
        {
            var sheet = workbook.Sheets[i];
            Part(zip, $"xl/worksheets/sheet{i + 1}.xml", x => SheetPart(x, sheet));
        }
    }

    public static string CleanText(string text)
    {
        var clean = new StringBuilder(Math.Min(text.Length, MaxCellLength));
        foreach (var rune in text.EnumerateRunes())
        {
            if (clean.Length + rune.Utf16SequenceLength > MaxCellLength)
            {
                break;
            }

            if (rune.Value is 0x9 or 0xA or 0xD || (rune.Value >= 0x20 && rune.Value is not (0xFFFE or 0xFFFF)))
            {
                clean.Append(rune.ToString());
            }
        }

        return clean.ToString();
    }

    private static List<string> SheetNames(IReadOnlyList<Sheet> sheets)
    {
        var names = new List<string>();
        foreach (var sheet in sheets)
        {
            var name = new string([.. sheet.Name.Where(c => c is not ('[' or ']' or ':' or '*' or '?' or '/' or '\\'))]).Trim();
            name = name.Length == 0 ? "Arkusz" : name[..Math.Min(name.Length, MaxSheetNameLength)];
            var unique = name;
            for (var n = 2; names.Contains(unique, StringComparer.OrdinalIgnoreCase); n++)
            {
                var suffix = $" ({n})";
                unique = name[..Math.Min(name.Length, MaxSheetNameLength - suffix.Length)] + suffix;
            }

            names.Add(unique);
        }

        return names;
    }

    private static void Part(ZipArchive zip, string path, Action<XmlWriter> write)
    {
        var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
        using var stream = entry.Open();
        using var xml = XmlWriter.Create(stream, Settings);
        xml.WriteStartDocument(standalone: true);
        write(xml);
        xml.WriteEndDocument();
    }

    private static void ContentTypes(XmlWriter x, int sheets)
    {
        const string ns = "http://schemas.openxmlformats.org/package/2006/content-types";
        x.WriteStartElement("Types", ns);
        Default(x, ns, "rels", "application/vnd.openxmlformats-package.relationships+xml");
        Default(x, ns, "xml", "application/xml");
        Override(x, ns, "/xl/workbook.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml");
        Override(x, ns, "/xl/styles.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml");
        for (var i = 1; i <= sheets; i++)
        {
            Override(x, ns, $"/xl/worksheets/sheet{i}.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml");
        }

        x.WriteEndElement();

        static void Default(XmlWriter x, string ns, string extension, string type)
        {
            x.WriteStartElement("Default", ns);
            x.WriteAttributeString("Extension", extension);
            x.WriteAttributeString("ContentType", type);
            x.WriteEndElement();
        }

        static void Override(XmlWriter x, string ns, string part, string type)
        {
            x.WriteStartElement("Override", ns);
            x.WriteAttributeString("PartName", part);
            x.WriteAttributeString("ContentType", type);
            x.WriteEndElement();
        }
    }

    private static void Rels(XmlWriter x, IEnumerable<(string Id, string Type, string Target)> items)
    {
        x.WriteStartElement("Relationships", PackageRelationships);
        foreach (var (id, type, target) in items)
        {
            x.WriteStartElement("Relationship", PackageRelationships);
            x.WriteAttributeString("Id", id);
            x.WriteAttributeString("Type", type);
            x.WriteAttributeString("Target", target);
            x.WriteEndElement();
        }

        x.WriteEndElement();
    }

    private static void WorkbookPart(XmlWriter x, List<string> names)
    {
        x.WriteStartElement("workbook", Main);
        x.WriteAttributeString("xmlns", "r", null, Relationships);
        x.WriteStartElement("sheets", Main);
        for (var i = 0; i < names.Count; i++)
        {
            x.WriteStartElement("sheet", Main);
            x.WriteAttributeString("name", names[i]);
            x.WriteAttributeString("sheetId", (i + 1).ToString(CultureInfo.InvariantCulture));
            x.WriteAttributeString("id", Relationships, $"rId{i + 1}");
            x.WriteEndElement();
        }

        x.WriteEndElement();
        x.WriteEndElement();
    }

    private static void Styles(XmlWriter x)
    {
        x.WriteStartElement("styleSheet", Main);
        x.WriteStartElement("fonts", Main);
        x.WriteAttributeString("count", "2");
        x.WriteStartElement("font", Main);
        x.WriteEndElement();
        x.WriteStartElement("font", Main);
        x.WriteStartElement("b", Main);
        x.WriteEndElement();
        x.WriteEndElement();
        x.WriteEndElement();
        x.WriteRaw("<fills count=\"1\"><fill><patternFill patternType=\"none\"/></fill></fills>");
        x.WriteRaw("<borders count=\"1\"><border/></borders>");
        x.WriteRaw("<cellStyleXfs count=\"1\"><xf/></cellStyleXfs>");
        x.WriteRaw("<cellXfs count=\"4\"><xf/><xf fontId=\"1\" applyFont=\"1\"/>"
            + "<xf numFmtId=\"14\" applyNumberFormat=\"1\"/><xf numFmtId=\"22\" applyNumberFormat=\"1\"/></cellXfs>");
        x.WriteEndElement();
    }

    private static void SheetPart(XmlWriter x, Sheet sheet)
    {
        var lastColumn = ColumnName(Math.Max(sheet.Columns.Count, 1) - 1);
        x.WriteStartElement("worksheet", Main);
        x.WriteRaw("<sheetViews><sheetView workbookViewId=\"0\"><pane ySplit=\"1\" topLeftCell=\"A2\" activePane=\"bottomLeft\" state=\"frozen\"/></sheetView></sheetViews>");
        if (sheet.Columns.Count > 0)
        {
            x.WriteStartElement("cols", Main);
            for (var i = 0; i < sheet.Columns.Count; i++)
            {
                x.WriteStartElement("col", Main);
                x.WriteAttributeString("min", (i + 1).ToString(CultureInfo.InvariantCulture));
                x.WriteAttributeString("max", (i + 1).ToString(CultureInfo.InvariantCulture));
                x.WriteAttributeString("width", sheet.Columns[i].Width.ToString(CultureInfo.InvariantCulture));
                x.WriteAttributeString("customWidth", "1");
                x.WriteEndElement();
            }

            x.WriteEndElement();
        }

        x.WriteStartElement("sheetData", Main);
        Row(x, 1, [.. sheet.Columns.Select(c => Cell.Of(c.Header))], HeaderStyle);
        for (var r = 0; r < sheet.Rows.Count; r++)
        {
            Row(x, r + 2, sheet.Rows[r], null);
        }

        x.WriteEndElement();
        x.WriteStartElement("autoFilter", Main);
        x.WriteAttributeString("ref", $"A1:{lastColumn}{sheet.Rows.Count + 1}");
        x.WriteEndElement();
        x.WriteEndElement();
    }

    private static void Row(XmlWriter x, int number, IReadOnlyList<Cell> cells, int? style)
    {
        x.WriteStartElement("row", Main);
        x.WriteAttributeString("r", number.ToString(CultureInfo.InvariantCulture));
        for (var c = 0; c < cells.Count; c++)
        {
            var cell = cells[c];
            if (cell.Kind == CellKind.Empty)
            {
                continue;
            }

            x.WriteStartElement("c", Main);
            x.WriteAttributeString("r", ColumnName(c) + number.ToString(CultureInfo.InvariantCulture));
            var cellStyle = style ?? cell.Kind switch
            {
                CellKind.Date => DateStyle,
                CellKind.DateTime => DateTimeStyle,
                _ => 0,
            };
            if (cellStyle != 0)
            {
                x.WriteAttributeString("s", cellStyle.ToString(CultureInfo.InvariantCulture));
            }

            if (cell.Kind == CellKind.Text)
            {
                x.WriteAttributeString("t", "inlineStr");
                x.WriteStartElement("is", Main);
                x.WriteStartElement("t", Main);
                x.WriteAttributeString("xml", "space", null, "preserve");
                x.WriteString(CleanText(cell.Text!));
                x.WriteEndElement();
                x.WriteEndElement();
            }
            else
            {
                var value = cell.Kind == CellKind.Number ? cell.Number!.Value : (decimal)cell.Moment!.Value.ToOADate();
                x.WriteElementString("v", Main, value.ToString(CultureInfo.InvariantCulture));
            }

            x.WriteEndElement();
        }

        x.WriteEndElement();
    }

    private static string ColumnName(int index)
    {
        var name = string.Empty;
        for (index++; index > 0; index = (index - 1) / 26)
        {
            name = (char)('A' + ((index - 1) % 26)) + name;
        }

        return name;
    }
}
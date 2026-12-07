using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using UbbEvents.Application.Exports;
using UbbEvents.Infrastructure.Exports;

namespace UbbEvents.IntegrationTests.Web;

public sealed class XlsxWorkbookWriterTests
{
    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private static ZipArchive Write(params Sheet[] sheets)
    {
        var stream = new MemoryStream();
        new XlsxWorkbookWriter().Write(new Workbook(sheets), stream);
        stream.Position = 0;
        return new ZipArchive(stream, ZipArchiveMode.Read);
    }

    private static XDocument Part(ZipArchive zip, string path)
    {
        using var stream = zip.GetEntry(path)!.Open();
        return XDocument.Load(stream);
    }

    private static Sheet Sheet(string name, params IReadOnlyList<Cell>[] rows) =>
        new(name, [new Column("Tytuł", 30), new Column("Liczba", 10), new Column("Dzień", 12)], rows);

    [Fact]
    public void PackageHasWorkbookStylesAndOneFilePerSheet()
    {
        using var zip = Write(Sheet("Oferty"), Sheet("Prowadzący"));

        Assert.Equal(
            ["[Content_Types].xml", "_rels/.rels", "xl/_rels/workbook.xml.rels", "xl/styles.xml", "xl/workbook.xml", "xl/worksheets/sheet1.xml", "xl/worksheets/sheet2.xml"],
            zip.Entries.Select(e => e.FullName).Order(StringComparer.Ordinal));
        Assert.Equal(["Oferty", "Prowadzący"], Part(zip, "xl/workbook.xml").Descendants(Main + "sheet").Select(s => (string)s.Attribute("name")!));
    }

    [Fact]
    public void HeaderIsFrozenFilteredAndValuesKeepTheirTypes()
    {
        using var zip = Write(Sheet("Oferty", [Cell.Of("Druk 3D"), Cell.Of(20m), Cell.Of(new DateOnly(2030, 5, 20))]));
        var sheet = Part(zip, "xl/worksheets/sheet1.xml");
        var cells = sheet.Descendants(Main + "row").ElementAt(1).Elements(Main + "c").ToList();

        Assert.Equal("frozen", (string)sheet.Descendants(Main + "pane").Single().Attribute("state")!);
        Assert.Equal("A1:C2", (string)sheet.Descendants(Main + "autoFilter").Single().Attribute("ref")!);
        Assert.Equal("1", (string)sheet.Descendants(Main + "row").First().Elements(Main + "c").First().Attribute("s")!);
        Assert.Equal(("inlineStr", "Druk 3D"), ((string)cells[0].Attribute("t")!, cells[0].Value));
        Assert.Equal("20", cells[1].Element(Main + "v")!.Value);
        Assert.Equal("2", (string)cells[2].Attribute("s")!);
        Assert.Equal(new DateTime(2030, 5, 20).ToOADate().ToString(CultureInfo.InvariantCulture), cells[2].Element(Main + "v")!.Value);
    }

    [Fact]
    public void FormulaLikeTextStaysTextAndBadCharactersAreRemoved()
    {
        using var zip = Write(Sheet("Oferty", [Cell.Of("=HYPERLINK(\"x\")"), Cell.Empty, Cell.Of("a\u0001b")]));
        var cells = Part(zip, "xl/worksheets/sheet1.xml").Descendants(Main + "row").ElementAt(1).Elements(Main + "c").ToList();

        Assert.Empty(cells.SelectMany(c => c.Elements(Main + "f")));
        Assert.Equal(["A2", "C2"], cells.Select(c => (string)c.Attribute("r")!));
        Assert.Equal(["=HYPERLINK(\"x\")", "ab"], cells.Select(c => c.Value));
    }

    [Fact]
    public void LongTextAndSheetNamesAreCut()
    {
        Assert.Equal(XlsxWorkbookWriter.MaxCellLength, XlsxWorkbookWriter.CleanText(new string('x', 40000)).Length);

        using var zip = Write(Sheet("Bardzo długa nazwa arkusza: oferty/zgłoszenia 2030"), Sheet("Bardzo długa nazwa arkusza: oferty/zgłoszenia 2030"));
        var names = Part(zip, "xl/workbook.xml").Descendants(Main + "sheet").Select(s => (string)s.Attribute("name")!).ToList();

        Assert.All(names, n => Assert.True(n.Length <= XlsxWorkbookWriter.MaxSheetNameLength));
        Assert.DoesNotContain(names, n => n.Contains(':', StringComparison.Ordinal) || n.Contains('/', StringComparison.Ordinal));
        Assert.Equal(2, names.Distinct().Count());
    }
}
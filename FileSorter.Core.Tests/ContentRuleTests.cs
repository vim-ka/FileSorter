using System.IO.Compression;
using System.Text;
using FileSorter.Models;
using FileSorter.Services;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace FileSorter.Core.Tests;

public class ContentRuleTests : IDisposable
{
    private readonly string _dir = TestData.NewTempDir("content");

    public ContentRuleTests() => FileContent.ClearCache();

    public void Dispose()
    {
        FileContent.ClearCache();
        try { Directory.Delete(_dir, true); } catch { }
    }

    private static FilterRuleSnapshot Contains(string value) => new(RuleField.Content, RuleOperator.Contains, value);

    private FileItem WriteBytes(string name, byte[] bytes)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllBytes(path, bytes);
        return TestData.ItemFromDisk(path);
    }

    private FileItem WriteZip(string name, params (string Entry, string Xml)[] entries)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            foreach (var (entry, xml) in entries)
            {
                using var w = new StreamWriter(zip.CreateEntry(entry).Open(), new UTF8Encoding(false));
                w.Write(xml);
            }
        }
        return WriteBytes(name, ms.ToArray());
    }

    [Fact]
    public void Operators_ForContent_AreContainsOnly()
    {
        Assert.Equal([RuleOperator.Contains], FilterRuleSnapshot.OperatorsFor(RuleField.Content));
        Assert.False(FilterRuleSnapshot.IsEvaluable(RuleField.Content, RuleOperator.Is, "x"));
    }

    [Fact]
    public void PlainText_MatchesInsideTheFile_NotTheName()
    {
        var file = WriteBytes("invoice.txt", Encoding.UTF8.GetBytes("Total due: 42 EUR\nThank you"));

        Assert.True(Contains("total DUE").Matches(file));
        Assert.False(Contains("invoice").Matches(file)); // the name is not the content
    }

    [Fact]
    public void PlainText_WhitespaceRunsCountAsOneSpace()
    {
        var file = WriteBytes("a.md", Encoding.UTF8.GetBytes("Purchase\r\n   order 17"));

        Assert.True(Contains("purchase order").Matches(file));
    }

    [Fact]
    public void PlainText_Utf16WithBom_AndAnsiWithoutBom()
    {
        var utf16 = WriteBytes("u.txt", [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("Счёт на оплату")]);
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var ansi = WriteBytes("a.txt", Encoding.GetEncoding(1251).GetBytes("Счёт на оплату"));

        Assert.True(Contains("счёт").Matches(utf16));
        Assert.Equal(System.Globalization.CultureInfo.CurrentCulture.TextInfo.ANSICodePage == 1251,
            Contains("счёт").Matches(ansi));
        Assert.False(Contains("Ñ÷").Matches(utf16));
    }

    [Fact]
    public void Docx_JoinsRunsOfAParagraph()
    {
        var file = WriteZip("doc.docx", ("word/document.xml", """
            <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body>
            <w:p><w:r><w:t>Con</w:t></w:r><w:r><w:t>tract</w:t></w:r></w:p>
            <w:p><w:r><w:t>number 5</w:t></w:r></w:p>
            </w:body></w:document>
            """));

        Assert.True(Contains("contract number 5").Matches(file));
        Assert.False(Contains("contractnumber").Matches(file));
    }

    [Fact]
    public void Xlsx_UsesStrings_NotCellValues()
    {
        var file = WriteZip("book.xlsx",
            ("xl/sharedStrings.xml", """
                <sst xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><si><t>Budget 2026</t></si></sst>
                """),
            ("xl/worksheets/sheet1.xml", """
                <worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData>
                <row><c t="s"><v>777</v></c><c t="inlineStr"><is><t>Inline note</t></is></c></row>
                </sheetData></worksheet>
                """));

        Assert.True(Contains("budget 2026").Matches(file));
        Assert.True(Contains("inline note").Matches(file));
        Assert.False(Contains("777").Matches(file));
    }

    [Fact]
    public void Pptx_ReadsSlides()
    {
        var file = WriteZip("deck.pptx", ("ppt/slides/slide1.xml", """
            <p:sld xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main"
                   xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main">
            <a:p><a:r><a:t>Quarterly review</a:t></a:r></a:p></p:sld>
            """));

        Assert.True(Contains("quarterly").Matches(file));
    }

    [Fact]
    public void Odt_ReadsContent()
    {
        var file = WriteZip("note.odt", ("content.xml", """
            <office:document-content xmlns:office="urn:oasis:names:tc:opendocument:xmlns:office:1.0"
                xmlns:text="urn:oasis:names:tc:opendocument:xmlns:text:1.0"><office:body><office:text>
            <text:p>Lease <text:span>agreement</text:span></text:p></office:text></office:body></office:document-content>
            """));

        Assert.True(Contains("lease agreement").Matches(file));
    }

    [Fact]
    public void Pdf_ReadsTheTextLayer()
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        builder.AddPage(PageSize.A4).AddText("Invoice INV-2026-001", 12, new PdfPoint(40, 700), font);
        var file = WriteBytes("scan.pdf", builder.Build());

        Assert.True(Contains("inv-2026-001").Matches(file));
        Assert.False(Contains("receipt").Matches(file));
    }

    [Fact]
    public void Unsupported_Broken_Or_MissingFiles_NeverMatch()
    {
        var image = WriteBytes("photo.jpg", Encoding.UTF8.GetBytes("hello"));
        var broken = WriteBytes("bad.docx", Encoding.UTF8.GetBytes("not a zip"));
        var brokenPdf = WriteBytes("bad.pdf", Encoding.UTF8.GetBytes("%PDF-1.4 garbage"));
        var missing = TestData.Item(Path.Combine(_dir, "gone.txt"));

        Assert.False(Contains("hello").Matches(image));
        Assert.False(Contains("zip").Matches(broken));
        Assert.False(Contains("garbage").Matches(brokenPdf));
        Assert.False(Contains("x").Matches(missing));
    }

    [Fact]
    public void Text_IsCachedByPathSizeAndModifiedTime()
    {
        var path = Path.Combine(_dir, "c.txt");
        File.WriteAllText(path, "first version");
        var file = TestData.ItemFromDisk(path);
        Assert.True(Contains("first").Matches(file));

        // Same size and timestamp: the cached text is used, the file isn't read again
        var stamp = File.GetLastWriteTimeUtc(path);
        File.WriteAllText(path, "other version");
        File.SetLastWriteTimeUtc(path, stamp);
        Assert.True(Contains("first").Matches(TestData.ItemFromDisk(path)));

        // A change is picked up
        File.WriteAllText(path, "second version!");
        Assert.True(Contains("second").Matches(TestData.ItemFromDisk(path)));
    }

    [Fact]
    public void OnlyTheFirstMillionCharactersAreSearched()
    {
        var text = new string('a', FileContent.MaxChars) + " needle";
        var file = WriteBytes("big.txt", Encoding.ASCII.GetBytes(text));

        Assert.False(Contains("needle").Matches(file));
    }

    [Fact]
    public void AllRule_ChecksContentLast_SoCheapConditionsSkipTheRead()
    {
        var file = WriteBytes("report.txt", Encoding.UTF8.GetBytes("secret"));
        var rule = new RoutingRuleSnapshot([Contains("secret"), new(RuleField.Extension, RuleOperator.Is, "pdf")], true, "X");

        Assert.False(rule.Matches(file));
        Assert.Equal(0, FileContent.CachedFiles); // content was never read
    }
}

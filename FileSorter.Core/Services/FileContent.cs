using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Unicode;
using System.Xml;
using FileSorter.Models;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace FileSorter.Services;

/// <summary>
/// Text inside files for "Content contains" rule conditions: plain text, Office Open XML
/// (docx/xlsx/pptx), OpenDocument text and PDF text layers. Whitespace runs are collapsed to one
/// space and only the first <see cref="MaxChars"/> characters are kept. Extracted text is cached
/// by path + size + modification time. Thread-safe; does file I/O — call off the UI thread.
/// </summary>
public static class FileContent
{
    /// <summary>Larger files are never read.</summary>
    public const long MaxFileBytes = 50L * 1024 * 1024;
    /// <summary>Characters of text kept per file.</summary>
    public const int MaxChars = 1_000_000;
    /// <summary>Characters the cache may hold across files before the least recently used are dropped.</summary>
    private const long CacheBudgetChars = 32_000_000;

    private static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".text", ".md", ".markdown", ".csv", ".tsv", ".log", ".json", ".xml", ".html", ".htm",
        ".ini", ".cfg", ".conf", ".yaml", ".yml", ".toml", ".sql", ".srt", ".tex", ".css", ".scss",
        ".cs", ".js", ".ts", ".jsx", ".tsx", ".py", ".java", ".kt", ".c", ".cpp", ".h", ".hpp", ".go",
        ".rs", ".rb", ".php", ".swift", ".sh", ".ps1", ".bat", ".cmd", ".vb", ".fs"
    };

    private static readonly HashSet<string> OtherExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".docx", ".xlsx", ".pptx", ".odt", ".pdf"
    };

    public static bool IsSupported(string extension) =>
        TextExtensions.Contains(extension) || OtherExtensions.Contains(extension);

    /// <summary>
    /// Whether the file's text contains <paramref name="value"/>, ignoring case and treating any
    /// whitespace run as one space. Unsupported, too large or unreadable files never match.
    /// </summary>
    public static bool Contains(FileItem file, string value)
    {
        var needle = NormalizeWhitespace(value.AsSpan(), int.MaxValue).Trim();
        if (needle.Length == 0) return false;
        var text = GetText(file.FullPath);
        return text != null && text.Contains(needle, StringComparison.OrdinalIgnoreCase);
    }

    // ---- Cache ----

    private sealed record Entry(string Path, long Size, DateTime ModifiedUtc, string Text);

    private static readonly object Gate = new();
    private static readonly Dictionary<string, LinkedListNode<Entry>> Index = new(StringComparer.OrdinalIgnoreCase);
    private static readonly LinkedList<Entry> Lru = new(); // most recently used first
    private static long _cachedChars;

    internal static int CachedFiles
    {
        get { lock (Gate) return Index.Count; }
    }

    internal static void ClearCache()
    {
        lock (Gate)
        {
            Index.Clear();
            Lru.Clear();
            _cachedChars = 0;
        }
    }

    /// <summary>The file's normalized text, or null if it is unsupported, too large or unreadable.</summary>
    private static string? GetText(string path)
    {
        var ext = System.IO.Path.GetExtension(path);
        if (!IsSupported(ext)) return null;

        FileInfo info;
        try
        {
            info = new FileInfo(path);
            if (!info.Exists || info.Length > MaxFileBytes) return null;
        }
        catch
        {
            return null;
        }

        var size = info.Length;
        var modified = info.LastWriteTimeUtc;
        lock (Gate)
        {
            if (Index.TryGetValue(path, out var node))
            {
                if (node.Value.Size == size && node.Value.ModifiedUtc == modified)
                {
                    Lru.Remove(node);
                    Lru.AddFirst(node);
                    return node.Value.Text;
                }
                Remove(node);
            }
        }

        string text;
        try
        {
            text = Extract(path, ext);
        }
        catch
        {
            text = ""; // unreadable now (locked, broken, encrypted) — remembered until the file changes
        }

        lock (Gate)
        {
            if (Index.TryGetValue(path, out var existing))
                Remove(existing); // another thread got there first
            var node = Lru.AddFirst(new Entry(path, size, modified, text));
            Index[path] = node;
            _cachedChars += text.Length;
            while (_cachedChars > CacheBudgetChars && Lru.Last is { } last && last != node)
                Remove(last);
        }
        return text;
    }

    private static void Remove(LinkedListNode<Entry> node)
    {
        Lru.Remove(node);
        Index.Remove(node.Value.Path);
        _cachedChars -= node.Value.Text.Length;
    }

    // ---- Extraction ----

    private static string Extract(string path, string ext) => ext.ToLowerInvariant() switch
    {
        ".docx" => FromZip(path, n => n == "word/document.xml"
                                      || (n.StartsWith("word/header") || n.StartsWith("word/footer")) && n.EndsWith(".xml"),
            OfficeOpenXml),
        ".xlsx" => FromZip(path, n => n == "xl/sharedStrings.xml"
                                      || n.StartsWith("xl/worksheets/") && n.EndsWith(".xml"),
            OfficeOpenXml),
        ".pptx" => FromZip(path, n => n.StartsWith("ppt/slides/slide") && n.EndsWith(".xml"), OfficeOpenXml),
        ".odt" => FromZip(path, n => n == "content.xml", OpenDocument),
        ".pdf" => FromPdf(path),
        _ => FromPlainText(path)
    };

    private static string FromPlainText(string path)
    {
        // A character takes at most 4 bytes in any encoding we decode
        const int maxBytes = MaxChars * 4;
        byte[] bytes;
        bool truncated;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            truncated = stream.Length > maxBytes;
            bytes = new byte[Math.Min(stream.Length, maxBytes)];
            stream.ReadExactly(bytes);
        }
        return NormalizeWhitespace(Decode(bytes, truncated), MaxChars);
    }

    private static string Decode(byte[] bytes, bool truncated)
    {
        ReadOnlySpan<byte> span = bytes;
        if (span.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
            return Encoding.UTF8.GetString(span[3..]);
        if (span.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE]))
            return Encoding.Unicode.GetString(span[2..]);
        if (span.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF]))
            return Encoding.BigEndianUnicode.GetString(span[2..]);

        // A read cut short may end in the middle of a UTF-8 sequence — drop that partial character
        if (truncated)
        {
            int i = span.Length - 1;
            while (i > 0 && span.Length - i < 4 && (span[i] & 0xC0) == 0x80) i--;
            if (i >= 0 && span[i] >= 0xC0) span = span[..i];
        }
        if (Utf8.IsValid(span))
            return Encoding.UTF8.GetString(span);
        return AnsiEncoding.Value.GetString(span);
    }

    /// <summary>The system's legacy code page (cp1251 on Russian Windows), for text files without BOM that aren't UTF-8.</summary>
    private static readonly Lazy<Encoding> AnsiEncoding = new(() =>
    {
        try
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.ANSICodePage);
        }
        catch
        {
            return Encoding.Latin1;
        }
    });

    private static string FromZip(string path, Func<string, bool> wanted, Action<XmlReader, TextSink> read)
    {
        using var zip = ZipFile.OpenRead(path);
        var sink = new TextSink();
        var entries = zip.Entries
            .Where(e => wanted(e.FullName.Replace('\\', '/')))
            .OrderBy(e => e.FullName, NaturalComparer.Instance);
        foreach (var entry in entries)
        {
            using var stream = entry.Open();
            using var reader = XmlReader.Create(stream, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreComments = true
            });
            read(reader, sink);
            sink.Break();
            if (sink.Full) break;
        }
        return sink.ToString();
    }

    /// <summary>docx/xlsx/pptx: only &lt;t&gt; elements hold text (cell &lt;v&gt; values are numbers or string indexes).</summary>
    private static void OfficeOpenXml(XmlReader reader, TextSink sink)
    {
        bool inText = false;
        while (!sink.Full && reader.Read())
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element when reader.LocalName == "t":
                    inText = !reader.IsEmptyElement;
                    break;
                case XmlNodeType.Element when reader.LocalName is "tab" or "br":
                    sink.Break();
                    break;
                case XmlNodeType.Text or XmlNodeType.SignificantWhitespace or XmlNodeType.Whitespace when inText:
                    sink.Append(reader.Value);
                    break;
                case XmlNodeType.EndElement when reader.LocalName == "t":
                    inText = false;
                    break;
                case XmlNodeType.EndElement when reader.LocalName is "p" or "si" or "c" or "tc":
                    sink.Break();
                    break;
            }
        }
    }

    /// <summary>OpenDocument: all text, paragraphs and headings separated.</summary>
    private static void OpenDocument(XmlReader reader, TextSink sink)
    {
        while (!sink.Full && reader.Read())
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Text or XmlNodeType.SignificantWhitespace:
                    sink.Append(reader.Value);
                    break;
                case XmlNodeType.Element when reader.LocalName is "s" or "tab" or "line-break":
                    sink.Break();
                    break;
                case XmlNodeType.EndElement when reader.LocalName is "p" or "h":
                    sink.Break();
                    break;
            }
        }
    }

    private static string FromPdf(string path)
    {
        using var document = PdfDocument.Open(path);
        var sink = new TextSink();
        foreach (var page in document.GetPages())
        {
            sink.Append(ContentOrderTextExtractor.GetText(page));
            sink.Break();
            if (sink.Full) break;
        }
        return sink.ToString();
    }

    /// <summary>Collects text with whitespace collapsed, up to <see cref="MaxChars"/>.</summary>
    private sealed class TextSink
    {
        private readonly StringBuilder _sb = new();
        private bool _pendingSpace;

        public bool Full => _sb.Length >= MaxChars;

        public void Append(string text)
        {
            foreach (var ch in text)
            {
                if (Full) return;
                if (char.IsWhiteSpace(ch))
                {
                    _pendingSpace = true;
                    continue;
                }
                if (_pendingSpace && _sb.Length > 0) _sb.Append(' ');
                _pendingSpace = false;
                _sb.Append(ch);
            }
        }

        public void Break() => _pendingSpace = true;

        public override string ToString() => _sb.ToString();
    }

    private static string NormalizeWhitespace(ReadOnlySpan<char> text, int maxChars)
    {
        var sink = new StringBuilder(Math.Min(text.Length, maxChars));
        bool pendingSpace = false;
        foreach (var ch in text)
        {
            if (sink.Length >= maxChars) break;
            if (char.IsWhiteSpace(ch))
            {
                pendingSpace = true;
                continue;
            }
            if (pendingSpace && sink.Length > 0) sink.Append(' ');
            pendingSpace = false;
            sink.Append(ch);
        }
        return sink.ToString();
    }

    private static string NormalizeWhitespace(string text, int maxChars) => NormalizeWhitespace(text.AsSpan(), maxChars);
}

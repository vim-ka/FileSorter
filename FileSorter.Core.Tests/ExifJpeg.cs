using System.Text;

namespace FileSorter.Core.Tests;

/// <summary>
/// Writes a minimal JPEG (no image data) carrying EXIF camera / date taken / GPS / XPKeywords and
/// optionally an XMP packet with dc:subject keywords — enough for MetadataExtractor.
/// </summary>
internal static class ExifJpeg
{
    private sealed record Entry(ushort Tag, ushort Type, uint Count, byte[] Value);

    private const ushort Byte = 1, Ascii = 2, Long = 4, Rational = 5;

    public static string Write(string path, string? make = null, string? model = null,
        double? lat = null, double? lon = null, DateTime? taken = null,
        string? xpKeywords = null, string[]? xmpSubjects = null)
    {
        var ifd0 = new List<Entry>();
        if (make != null) ifd0.Add(AsciiEntry(0x010F, make));
        if (model != null) ifd0.Add(AsciiEntry(0x0110, model));

        var exif = new List<Entry>();
        if (taken is { } t) exif.Add(AsciiEntry(0x9003, t.ToString("yyyy:MM:dd HH:mm:ss")));

        var gps = new List<Entry>();
        if (lat is { } la && lon is { } lo)
        {
            gps.Add(AsciiEntry(0x0001, la >= 0 ? "N" : "S"));
            gps.Add(new Entry(0x0002, Rational, 3, Dms(Math.Abs(la))));
            gps.Add(AsciiEntry(0x0003, lo >= 0 ? "E" : "W"));
            gps.Add(new Entry(0x0004, Rational, 3, Dms(Math.Abs(lo))));
        }

        // Layout: header | IFD0 | Exif IFD | GPS IFD | out-of-line values
        static int Size(int entries) => 2 + 12 * entries + 4;
        int ifd0Count = ifd0.Count + (exif.Count > 0 ? 1 : 0) + (gps.Count > 0 ? 1 : 0) + (xpKeywords != null ? 1 : 0);
        int exifOffset = 8 + Size(ifd0Count);
        int gpsOffset = exifOffset + (exif.Count > 0 ? Size(exif.Count) : 0);
        int dataOffset = gpsOffset + (gps.Count > 0 ? Size(gps.Count) : 0);

        if (exif.Count > 0) ifd0.Add(new Entry(0x8769, Long, 1, BitConverter.GetBytes((uint)exifOffset)));
        if (gps.Count > 0) ifd0.Add(new Entry(0x8825, Long, 1, BitConverter.GetBytes((uint)gpsOffset)));
        if (xpKeywords != null)
        {
            var bytes = Encoding.Unicode.GetBytes(xpKeywords + "\0");
            ifd0.Add(new Entry(0x9C9E, Byte, (uint)bytes.Length, bytes));
        }

        var data = new MemoryStream();
        var tiff = new MemoryStream();
        tiff.Write("II*\0"u8);
        tiff.Write(BitConverter.GetBytes(8u));
        WriteIfd(tiff, ifd0, data, dataOffset);
        if (exif.Count > 0) WriteIfd(tiff, exif, data, dataOffset);
        if (gps.Count > 0) WriteIfd(tiff, gps, data, dataOffset);
        data.WriteTo(tiff);

        using var jpeg = File.Create(path);
        jpeg.Write([0xFF, 0xD8]);
        Segment(jpeg, 0xE1, [.. "Exif\0\0"u8, .. tiff.ToArray()]);
        if (xmpSubjects != null)
        {
            var items = string.Concat(xmpSubjects.Select(s => $"<rdf:li>{s}</rdf:li>"));
            var xmp = "<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\">"
                      + "<rdf:Description rdf:about=\"\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\">"
                      + $"<dc:subject><rdf:Bag>{items}</rdf:Bag></dc:subject></rdf:Description></rdf:RDF></x:xmpmeta>";
            Segment(jpeg, 0xE1, [.. "http://ns.adobe.com/xap/1.0/\0"u8, .. Encoding.UTF8.GetBytes(xmp)]);
        }
        jpeg.Write([0xFF, 0xD9]);
        return path;
    }

    private static Entry AsciiEntry(ushort tag, string value)
    {
        var bytes = Encoding.ASCII.GetBytes(value + "\0");
        return new Entry(tag, Ascii, (uint)bytes.Length, bytes);
    }

    /// <summary>Degrees as three rationals: degrees, minutes, seconds × 10000.</summary>
    private static byte[] Dms(double value)
    {
        var deg = (uint)value;
        var minutes = (value - deg) * 60;
        var min = (uint)minutes;
        var sec = (uint)Math.Round((minutes - min) * 60 * 10000);
        return [.. Rat(deg, 1), .. Rat(min, 1), .. Rat(sec, 10000)];

        static byte[] Rat(uint n, uint d) => [.. BitConverter.GetBytes(n), .. BitConverter.GetBytes(d)];
    }

    private static void WriteIfd(Stream tiff, List<Entry> entries, MemoryStream data, int dataOffset)
    {
        tiff.Write(BitConverter.GetBytes((ushort)entries.Count));
        foreach (var e in entries.OrderBy(e => e.Tag))
        {
            tiff.Write(BitConverter.GetBytes(e.Tag));
            tiff.Write(BitConverter.GetBytes(e.Type));
            tiff.Write(BitConverter.GetBytes(e.Count));
            if (e.Value.Length <= 4)
            {
                tiff.Write(e.Value);
                tiff.Write(new byte[4 - e.Value.Length]);
            }
            else
            {
                tiff.Write(BitConverter.GetBytes((uint)(dataOffset + data.Length)));
                data.Write(e.Value);
                if (data.Length % 2 == 1) data.WriteByte(0);
            }
        }
        tiff.Write(BitConverter.GetBytes(0u)); // no next IFD
    }

    private static void Segment(Stream jpeg, byte marker, byte[] payload)
    {
        jpeg.Write([0xFF, marker, (byte)((payload.Length + 2) >> 8), (byte)((payload.Length + 2) & 0xFF)]);
        jpeg.Write(payload);
    }
}

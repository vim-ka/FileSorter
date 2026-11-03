"""
Builds the offline place data FileSorter.Core uses to turn photo GPS coordinates into a country
and a city (FileSorter.Core/Resources/Geo/*.bin.gz, embedded resources read by GeoLookup).

Sources (downloaded into --work, default ./.geodata-work):
  - Natural Earth 1:50m Admin 0 countries — public domain, https://www.naturalearthdata.com/
  - GeoNames cities5000 — CC BY 4.0, https://www.geonames.org/ (attribution in README.md)

Usage:  python tools/geodata/build_geodata.py [--work DIR]

Formats (little-endian, gzip; strings = .NET BinaryWriter strings: 7-bit length + UTF-8):
  countries: int32 count, then per country: 2-byte ASCII ISO code ("--" if none), string name,
             string Russian name, int32 ring count, per ring: int32 point count, float32 lon/lat pairs
  cities:    int32 count, then per city: string name, float32 lat, float32 lon,
             uint32 population, 2-byte ASCII country code
"""
import argparse, gzip, io, os, struct, urllib.request, zipfile

NE_URL = "https://naciscdn.org/naturalearth/50m/cultural/ne_50m_admin_0_countries.zip"
GN_URL = "https://download.geonames.org/export/dump/cities5000.zip"
# Parts of a city, historical, abandoned, destroyed places — not what a photo was taken "in"
SKIP_FEATURES = {"PPLX", "PPLH", "PPLQ", "PPLW", "PPLCH"}

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
OUT = os.path.join(ROOT, "FileSorter.Core", "Resources", "Geo")


def fetch(url, work):
    path = os.path.join(work, url.rsplit("/", 1)[1])
    if not os.path.exists(path):
        print("downloading", url)
        urllib.request.urlretrieve(url, path)
    return zipfile.ZipFile(path)


def string(value):
    data = value.encode("utf-8")
    n, prefix = len(data), bytearray()
    while n >= 0x80:
        prefix.append((n & 0x7F) | 0x80)
        n >>= 7
    prefix.append(n)
    return bytes(prefix) + data


def code(value):
    value = (value or "").strip().upper()
    return (value if len(value) == 2 and value.isalpha() else "--").encode("ascii")


def read_dbf(data):
    count, header_len, record_len = struct.unpack_from("<IHH", data, 4)
    fields, pos = [], 32
    while data[pos] != 0x0D:
        name = data[pos:pos + 11].split(b"\0")[0].decode("ascii")
        fields.append((name, data[pos + 16]))
        pos += 32
    records = []
    for i in range(count):
        rec, off, row = header_len + i * record_len, 1, {}
        for name, length in fields:
            row[name] = data[rec + off:rec + off + length].decode("utf-8", "replace").strip("\0 ")
            off += length
        records.append(row)
    return records


def read_shp(data):
    shapes, pos = [], 100
    while pos < len(data):
        _, words = struct.unpack_from(">ii", data, pos)
        content = pos + 8
        shape_type = struct.unpack_from("<i", data, content)[0]
        rings = []
        if shape_type == 5:  # polygon
            parts, points = struct.unpack_from("<ii", data, content + 36)
            starts = list(struct.unpack_from(f"<{parts}i", data, content + 44)) + [points]
            base = content + 44 + 4 * parts
            for a, b in zip(starts, starts[1:]):
                rings.append([struct.unpack_from("<dd", data, base + 16 * k) for k in range(a, b)])
        shapes.append(rings)
        pos = content + words * 2
    return shapes


def countries(work):
    z = fetch(NE_URL, work)
    shapes = read_shp(z.read("ne_50m_admin_0_countries.shp"))
    rows = read_dbf(z.read("ne_50m_admin_0_countries.dbf"))
    out, points = io.BytesIO(), 0
    out.write(struct.pack("<i", len(rows)))
    for row, rings in zip(rows, shapes):
        iso = row["ISO_A2_EH"] if row["ISO_A2_EH"] not in ("", "-99") else row["ISO_A2"]
        # Short names, but not abbreviated ones ("Bosnia and Herz.": a trailing dot breaks folder names)
        name = row["NAME"] if "." not in row["NAME"] else row["NAME_EN"]
        out.write(code(iso) + string(name) + string(row.get("NAME_RU", "")))
        out.write(struct.pack("<i", len(rings)))
        for ring in rings:
            out.write(struct.pack("<i", len(ring)))
            out.write(b"".join(struct.pack("<ff", x, y) for x, y in ring))
            points += len(ring)
    print(f"countries: {len(rows)}, points: {points}")
    return out.getvalue()


def cities(work):
    z = fetch(GN_URL, work)
    out, n = io.BytesIO(), 0
    body = io.BytesIO()
    for line in z.read("cities5000.txt").decode("utf-8").splitlines():
        f = line.split("\t")
        if f[7] in SKIP_FEATURES:
            continue
        body.write(string(f[1]) + struct.pack("<ffI", float(f[4]), float(f[5]), int(f[14] or 0)) + code(f[8]))
        n += 1
    out.write(struct.pack("<i", n) + body.getvalue())
    print(f"cities: {n}")
    return out.getvalue()


def save(name, data):
    path = os.path.join(OUT, name)
    with open(path, "wb") as f:
        # mtime=0: the same sources give byte-identical files
        with gzip.GzipFile(fileobj=f, mode="wb", mtime=0, compresslevel=9) as g:
            g.write(data)
    print(f"{path}: {os.path.getsize(path)} bytes")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--work", default=os.path.join(ROOT, ".geodata-work"))
    args = parser.parse_args()
    os.makedirs(args.work, exist_ok=True)
    os.makedirs(OUT, exist_ok=True)
    save("countries.bin.gz", countries(args.work))
    save("cities.bin.gz", cities(args.work))

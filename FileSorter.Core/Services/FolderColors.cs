using FileSorter.Models;

namespace FileSorter.Services;

/// <summary>Colors that tell folders apart (the folder list dot, the drop zone frame), by list position.</summary>
public static class FolderColors
{
    private static readonly RgbColor[] Palette =
    [
        new(0x4F, 0x8C, 0xFF), // blue
        new(0xF2, 0x9E, 0x38), // orange
        new(0x3D, 0xB8, 0x7A), // green
        new(0xD9, 0x5C, 0xC8), // pink
        new(0x8E, 0x6C, 0xF0), // violet
        new(0x2E, 0xB8, 0xC4), // teal
        new(0xE5, 0x5B, 0x5B), // red
        new(0xC9, 0xB0, 0x37), // olive
    ];

    public static RgbColor For(int index) => Palette[((index % Palette.Length) + Palette.Length) % Palette.Length];
}

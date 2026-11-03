namespace FileSorter.Services;

/// <summary>
/// Command line of a drop: <c>--drop &lt;paths…&gt;</c> uses the drop zone's folder,
/// <c>--drop-to &lt;folder&gt; &lt;paths…&gt;</c> a given one (a folder not in the list gets the default profile).
/// Explorer's "Send to" appends the chosen paths to <c>--drop</c>.
/// </summary>
public sealed record DropCommand(string? ProfilePath, IReadOnlyList<string> Paths)
{
    public const string DropArgument = "--drop";
    public const string DropToArgument = "--drop-to";

    /// <summary>The drop the arguments ask for; null when they don't start with one.</summary>
    public static DropCommand? TryParse(IReadOnlyList<string> args)
    {
        if (args.Count == 0) return null;
        if (string.Equals(args[0], DropArgument, StringComparison.OrdinalIgnoreCase))
            return new DropCommand(null, args.Skip(1).ToList());
        if (string.Equals(args[0], DropToArgument, StringComparison.OrdinalIgnoreCase) && args.Count >= 2)
            return new DropCommand(args[1], args.Skip(2).ToList());
        return null;
    }
}

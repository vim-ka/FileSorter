using FileSorter.Models;

namespace FileSorter.Services;

/// <summary>
/// Narrows a built preview to some top-level groups (a donut segment the user clicked).
/// Display only: what gets organized is decided by the request, never by the focus.
/// </summary>
public static class PreviewFocus
{
    /// <summary>
    /// Keeps only top-level groups named in <paramref name="groups"/> (case-insensitive) in every root
    /// and in the view groups. Roots are shallow copies; the groups themselves are shared with
    /// <paramref name="result"/>, which is left unchanged. Null returns the result as it is.
    /// </summary>
    public static PreviewResult Apply(PreviewResult result, IReadOnlySet<string>? groups)
    {
        if (groups == null) return result;

        var roots = result.Roots.Select(root =>
        {
            var copy = new PreviewItem
            {
                Name = root.Name, Icon = root.Icon, IsFolder = root.IsFolder,
                FileCount = root.FileCount, File = root.File, IsExpanded = root.IsExpanded
            };
            foreach (var child in root.Children.Where(c => groups.Contains(c.Name)))
                copy.Children.Add(child);
            return copy;
        }).ToList();
        var viewGroups = result.ViewGroups.Where(g => groups.Contains(g.GroupName)).ToList();

        return result with
        {
            Roots = roots,
            ViewGroups = viewGroups,
            FileCount = viewGroups.Sum(g => g.FileCount),
            GroupCount = viewGroups.Select(g => g.GroupName).Distinct(StringComparer.OrdinalIgnoreCase).Count()
        };
    }
}

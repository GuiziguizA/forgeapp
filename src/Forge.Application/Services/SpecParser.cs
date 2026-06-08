using System.Text.RegularExpressions;

namespace Forge.Application.Services;

public static class SpecParser
{
    // Matches lines like: - **CA1** — ... or **CA1** — ...
    private static readonly Regex CaPattern =
        new(@"^\s*[-*]?\s*\*\*CA\d+\*\*.*$", RegexOptions.Multiline | RegexOptions.Compiled);

    public static IReadOnlyList<string> ExtractCriteria(string markdownContent)
    {
        var matches = CaPattern.Matches(markdownContent);
        return matches.Select(m => m.Value.Trim()).ToList().AsReadOnly();
    }
}

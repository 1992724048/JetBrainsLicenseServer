using System.Text.RegularExpressions;

namespace JetBrainsLicenseServer.Core.Search;

public readonly record struct SearchFields(string? Name, string? Description, string? ProductCode, string? Id);

public static partial class SearchRanking
{
    private const int ExactNameScore = 100;
    private const int NamePrefixScore = 50;
    private const int NameContainsScore = 30;
    private const int DescriptionContainsScore = 20;
    private const int CodeOrIdContainsScore = 10;

    public static string Normalize(string? text)
    {
        if (string.IsNullOrEmpty(text)) {
            return "";
        }

        return Separators().Replace(text.ToLowerInvariant(), "");
    }

    public static int Score(string searchTerm, in SearchFields fields)
    {
        string normalizedTerm = Normalize(searchTerm);
        int score = 0;

        string name = Normalize(fields.Name);
        if (name == normalizedTerm) {
            score += ExactNameScore;
        } else if (name.StartsWith(normalizedTerm, StringComparison.Ordinal)) {
            score += NamePrefixScore;
        } else if (name.Contains(normalizedTerm, StringComparison.Ordinal)) {
            score += NameContainsScore;
        }

        if (!string.IsNullOrEmpty(fields.Description) &&
            Normalize(fields.Description).Contains(normalizedTerm, StringComparison.Ordinal)) {
            score += DescriptionContainsScore;
        }

        bool productCodeMatches = !string.IsNullOrEmpty(fields.ProductCode) &&
            Normalize(fields.ProductCode).Contains(normalizedTerm, StringComparison.Ordinal);
        bool idMatches = Normalize(fields.Id).Contains(normalizedTerm, StringComparison.Ordinal);
        if (productCodeMatches || idMatches) {
            score += CodeOrIdContainsScore;
        }

        return score;
    }

    public static IReadOnlyList<T> FilterAndSort<T>(IReadOnlyList<T> items, string query, Func<T, SearchFields> fieldsOf)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(fieldsOf);

        string searchTerm = Normalize(query);
        if (searchTerm.Length == 0) {
            return items;
        }

        List<(T Item, int Score)> matches = [];
        foreach (T item in items) {
            SearchFields fields = fieldsOf(item);
            string combined = string.Join(
                ' ',
                Normalize(fields.Name),
                Normalize(fields.Description),
                Normalize(fields.ProductCode),
                Normalize(fields.Id));
            if (combined.Contains(searchTerm, StringComparison.Ordinal)) {
                matches.Add((item, Score(searchTerm, fields)));
            }
        }

        return matches
            .OrderByDescending(match => match.Score)
            .Select(match => match.Item)
            .ToList();
    }

    [GeneratedRegex(@"[\s._-]+")]
    private static partial Regex Separators();
}

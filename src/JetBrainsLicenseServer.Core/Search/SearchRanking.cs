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
        if (string.IsNullOrEmpty(text))
        {
            return "";
        }

        return Separators().Replace(text.ToLowerInvariant(), "");
    }

    public static int Score(string searchTerm, in SearchFields fields)
    {
        string normalizedTerm = Normalize(searchTerm);
        if (normalizedTerm.Length == 0)
        {
            return 0;
        }

        return ScoreNormalized(normalizedTerm, NormalizeFields(fields));
    }

    public static IReadOnlyList<T> FilterAndSort<T>(IReadOnlyList<T> items, string query, Func<T, SearchFields> fieldsOf)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(fieldsOf);

        string searchTerm = Normalize(query);
        if (searchTerm.Length == 0)
        {
            return items;
        }

        List<(T Item, int Score)> matches = [];
        foreach (T item in items)
        {
            SearchFields fields = fieldsOf(item);
            NormalizedFields normalizedFields = NormalizeFields(fields);
            string combined = string.Join(
                ' ',
                normalizedFields.Name,
                normalizedFields.Description,
                normalizedFields.ProductCode,
                normalizedFields.Id);
            if (combined.Contains(searchTerm, StringComparison.Ordinal))
            {
                matches.Add((item, ScoreNormalized(searchTerm, normalizedFields)));
            }
        }

        return matches
            .OrderByDescending(match => match.Score)
            .Select(match => match.Item)
            .ToList();
    }

    [GeneratedRegex(@"[\s._-]+")]
    private static partial Regex Separators();

    private static NormalizedFields NormalizeFields(in SearchFields fields)
    {
        return new NormalizedFields(
            Normalize(fields.Name),
            Normalize(fields.Description),
            Normalize(fields.ProductCode),
            Normalize(fields.Id));
    }

    private static int ScoreNormalized(string normalizedTerm, NormalizedFields fields)
    {
        int score = 0;

        if (fields.Name == normalizedTerm)
        {
            score += ExactNameScore;
        }
        else if (fields.Name.StartsWith(normalizedTerm, StringComparison.Ordinal))
        {
            score += NamePrefixScore;
        }
        else if (fields.Name.Contains(normalizedTerm, StringComparison.Ordinal))
        {
            score += NameContainsScore;
        }

        if (fields.Description.Contains(normalizedTerm, StringComparison.Ordinal))
        {
            score += DescriptionContainsScore;
        }

        if (fields.ProductCode.Contains(normalizedTerm, StringComparison.Ordinal) ||
            fields.Id.Contains(normalizedTerm, StringComparison.Ordinal))
        {
            score += CodeOrIdContainsScore;
        }

        return score;
    }

    private readonly record struct NormalizedFields(string Name, string Description, string ProductCode, string Id);
}

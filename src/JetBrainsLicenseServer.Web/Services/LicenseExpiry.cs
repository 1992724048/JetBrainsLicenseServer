using System.Globalization;

namespace JetBrainsLicenseServer.Web.Services;

public sealed record ExpiryShortcut(string Label, Func<DateOnly, DateOnly> Compute);

public static class LicenseExpiry
{
    public const string DateFormat = "yyyy-MM-dd";

    public static IReadOnlyList<ExpiryShortcut> Shortcuts { get; } =
    [
        new("30天", static today => today.AddDays(30)),
        new("90天", static today => today.AddDays(90)),
        new("6个月", static today => today.AddMonths(6)),
        new("1年", static today => today.AddYears(1)),
    ];

    public static DateOnly DefaultExpiry(DateOnly today)
    {
        return today.AddYears(1);
    }

    public static string Format(DateOnly date)
    {
        return date.ToString(DateFormat, CultureInfo.InvariantCulture);
    }

    public static bool TryParse(string? text, out DateOnly expiryDate)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            expiryDate = default;
            return false;
        }

        return DateOnly.TryParseExact(
            text.Trim(),
            DateFormat,
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out expiryDate);
    }

    public static bool IsShortcutActive(ExpiryShortcut shortcut, string? text, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(shortcut);

        return TryParse(text, out DateOnly expiryDate) && expiryDate == shortcut.Compute(today);
    }
}

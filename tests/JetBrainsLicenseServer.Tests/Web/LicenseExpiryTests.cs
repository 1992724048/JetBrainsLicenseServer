using System.Globalization;
using JetBrainsLicenseServer.Web.Services;

namespace JetBrainsLicenseServer.Tests.Web;

public sealed class LicenseExpiryTests
{
    [Theory]
    [InlineData("2027-12-23", 2027, 12, 23)]
    [InlineData(" 2027-12-23 ", 2027, 12, 23)]
    [InlineData("2028-02-29", 2028, 2, 29)]
    public void TryParse_AcceptsStrictIsoDate(string text, int year, int month, int day)
    {
        bool parsed = LicenseExpiry.TryParse(text, out DateOnly date);

        Assert.True(parsed);
        Assert.Equal(new DateOnly(year, month, day), date);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("2027-2-3")]
    [InlineData("2027/12/23")]
    [InlineData("2027-12-23T00:00")]
    [InlineData("2027-02-30")]
    [InlineData("2029-02-29")]
    [InlineData("not-a-date")]
    public void TryParse_RejectsInvalidOrNonIsoInput(string? text)
    {
        bool parsed = LicenseExpiry.TryParse(text, out DateOnly date);

        Assert.False(parsed);
        Assert.Equal(default, date);
    }

    [Fact]
    public void Format_UsesInvariantIsoPattern()
    {
        string formatted = LicenseExpiry.Format(new DateOnly(2027, 1, 5));

        Assert.Equal("2027-01-05", formatted);
        Assert.Equal(new DateOnly(2027, 1, 5), DateOnly.ParseExact(formatted, "yyyy-MM-dd", CultureInfo.InvariantCulture));
    }

    [Fact]
    public void DefaultExpiry_IsOneYearFromToday()
    {
        var today = new DateOnly(2028, 2, 29);

        Assert.Equal(new DateOnly(2029, 2, 28), LicenseExpiry.DefaultExpiry(today));
    }

    [Fact]
    public void Shortcuts_ExposeLabelsAndExpectedOffsets()
    {
        var today = new DateOnly(2026, 8, 31);

        Assert.Equal(new[] { "30天", "90天", "6个月", "1年" }, LicenseExpiry.Shortcuts.Select(shortcut => shortcut.Label));
        Assert.Equal(new DateOnly(2026, 9, 30), LicenseExpiry.Shortcuts[0].Compute(today));
        Assert.Equal(new DateOnly(2026, 11, 29), LicenseExpiry.Shortcuts[1].Compute(today));
        Assert.Equal(new DateOnly(2027, 2, 28), LicenseExpiry.Shortcuts[2].Compute(today));
        Assert.Equal(new DateOnly(2027, 8, 31), LicenseExpiry.Shortcuts[3].Compute(today));
    }

    [Fact]
    public void IsShortcutActive_MatchesOnlyParsedAndComputedDate()
    {
        var today = new DateOnly(2026, 12, 23);
        ExpiryShortcut monthShortcut = LicenseExpiry.Shortcuts[2];
        string matchingText = LicenseExpiry.Format(monthShortcut.Compute(today));

        Assert.True(LicenseExpiry.IsShortcutActive(monthShortcut, matchingText, today));
        Assert.False(LicenseExpiry.IsShortcutActive(monthShortcut, LicenseExpiry.Format(new DateOnly(2027, 6, 24)), today));
        Assert.False(LicenseExpiry.IsShortcutActive(monthShortcut, "bad-date", today));
        Assert.False(LicenseExpiry.IsShortcutActive(monthShortcut, null, today));
    }
}

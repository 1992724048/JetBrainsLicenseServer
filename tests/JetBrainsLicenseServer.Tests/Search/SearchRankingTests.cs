using JetBrainsLicenseServer.Core.Search;

namespace JetBrainsLicenseServer.Tests.Search;

public sealed class SearchRankingTests
{
    [Theory]
    [InlineData("IntelliJ IDEA", "intellijidea")]
    [InlineData("my_plugin-name.v2", "mypluginnamev2")]
    [InlineData("  Mixed\tCase\nText ", "mixedcasetext")]
    [InlineData("", "")]
    public void Normalize_LowercasesAndStripsSeparators(string input, string expected)
    {
        Assert.Equal(expected, SearchRanking.Normalize(input));
    }

    [Fact]
    public void Normalize_Null_ReturnsEmptyString()
    {
        Assert.Equal("", SearchRanking.Normalize(null));
    }

    [Theory]
    [InlineData("IntelliJ IDEA", null, null, null, "intellij idea", 100)]
    [InlineData("IntelliJ IDEA", null, null, null, "INTELLIJ IDEA", 100)]
    [InlineData("IntelliJ IDEA", null, null, null, "intellij", 50)]
    [InlineData("IntelliJ IDEA", null, null, null, "idea", 30)]
    [InlineData("PyCharm", "Python IDE for professionals", null, null, "profession", 20)]
    [InlineData("IntelliJ IDEA", null, "II,PCWMP,PSI", null, "pcwmp", 10)]
    [InlineData(".ignore", null, "PLOG", "25828", "25828", 10)]
    [InlineData("IntelliJ IDEA", "IntelliJ tools", "II,IntelliJ", "intellij-1", "intellij", 80)]
    [InlineData("Some Plugin", null, "pcwmp", "pcwmp", "pcwmp", 10)]
    [InlineData("PyCharm", "Python IDE", null, null, "idea", 0)]
    public void Score_AppliesWeightedTiers(
        string? name,
        string? description,
        string? productCode,
        string? id,
        string searchTerm,
        int expected)
    {
        SearchFields fields = new(name, description, productCode, id);

        Assert.Equal(expected, SearchRanking.Score(searchTerm, fields));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("._- ")]
    public void Score_EmptyOrSeparatorOnlySearchTerm_ReturnsZero(string searchTerm)
    {
        SearchFields fields = new("IntelliJ IDEA", "Description", "II,PCWMP", "25828");

        Assert.Equal(0, SearchRanking.Score(searchTerm, fields));
    }

    [Fact]
    public void Score_EmptySearchTerm_ReturnsZero_EvenWhenAllFieldsAreEmpty()
    {
        Assert.Equal(0, SearchRanking.Score("", new SearchFields(null, null, null, null)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("._- ")]
    public void FilterAndSort_EmptyQuery_ReturnsOriginalList(string query)
    {
        List<Item> items =
        [
            new Item("IntelliJ IDEA", null, "II", "1"),
            new Item("PyCharm", null, "PC", "2"),
        ];

        IReadOnlyList<Item> result = SearchRanking.FilterAndSort(items, query, FieldsOf);

        Assert.Same(items, result);
    }

    [Fact]
    public void FilterAndSort_RanksExactNameMatchFirst_AndKeepsStableOrderForTies()
    {
        Item exact = new("IDEA", null, null, "1");
        Item prefix = new("IdeaSpace", null, null, "2");
        Item containsFirst = new("My Idea Plugin", null, null, "3");
        Item containsSecond = new("IntelliJ IDEA", null, null, "4");
        Item unrelated = new("PyCharm", "Python IDE", "PC", "5");
        List<Item> items = [unrelated, containsFirst, prefix, containsSecond, exact];

        IReadOnlyList<Item> result = SearchRanking.FilterAndSort(items, "idea", FieldsOf);

        Assert.Equal([exact, prefix, containsFirst, containsSecond], result);
    }

    [Fact]
    public void FilterAndSort_CombinesScoresAcrossFields()
    {
        Item nameAndDescription = new("Alpha Tool", "Alpha description", null, "1");
        Item nameOnly = new("Alpha Tool", null, null, "2");

        IReadOnlyList<Item> result = SearchRanking.FilterAndSort([nameOnly, nameAndDescription], "alpha", FieldsOf);

        Assert.Equal([nameAndDescription, nameOnly], result);
    }

    [Fact]
    public void FilterAndSort_MatchesPluginById()
    {
        Item target = new(".ignore", "Ignore files", "PLOG", "25828");
        Item other = new(".env", "Env files", "PLOG", "14437");

        IReadOnlyList<Item> result = SearchRanking.FilterAndSort([target, other], "25828", FieldsOf);

        Assert.Equal([target], result);
    }

    [Fact]
    public void FilterAndSort_NormalizesQueryAndFields()
    {
        Item target = new("my-plugin.name", null, null, "1");
        Item other = new("Other", null, null, "2");

        IReadOnlyList<Item> result = SearchRanking.FilterAndSort([target, other], "  My_Plugin.Name ", FieldsOf);

        Assert.Equal([target], result);
    }

    [Fact]
    public void FilterAndSort_MatchesDescription_AndSkipsItemsWithAllNullFields()
    {
        Item target = new("Alpha", "Great tool for testing", "X", "1");
        Item unrelated = new("Gamma", "Nothing here", "GG", "3");
        Item empty = new(null, null, null, null);

        IReadOnlyList<Item> result = SearchRanking.FilterAndSort([target, unrelated, empty], "testing", FieldsOf);

        Assert.Equal([target], result);
    }

    [Fact]
    public void FilterAndSort_MatchesProductCode()
    {
        Item target = new("IntelliJ IDEA", "IDE", "II,PCWMP,PSI", "1");
        Item unrelated = new("PyCharm", "IDE", "PC", "2");

        IReadOnlyList<Item> result = SearchRanking.FilterAndSort([target, unrelated], "pcwmp", FieldsOf);

        Assert.Equal([target], result);
    }

    [Fact]
    public void FilterAndSort_NoMatches_ReturnsEmpty()
    {
        List<Item> items = [new Item("Alpha", null, null, "1")];

        IReadOnlyList<Item> result = SearchRanking.FilterAndSort(items, "zzz", FieldsOf);

        Assert.Empty(result);
    }

    private static SearchFields FieldsOf(Item item)
    {
        return new SearchFields(item.Name, item.Description, item.ProductCode, item.Id);
    }

    private sealed record Item(string? Name, string? Description, string? ProductCode, string? Id);
}

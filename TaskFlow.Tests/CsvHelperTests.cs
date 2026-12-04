using TaskFlow.Helpers;
using Xunit;

public class CsvHelperTests
{
    [Theory]
    [InlineData("=HYPERLINK(\"http://evil\")", "\"'=HYPERLINK(\"\"http://evil\"\")\"")] // formula neutralised, quotes doubled
    [InlineData("+cmd", "\"'+cmd\"")]
    [InlineData("@SUM(A1)", "\"'@SUM(A1)\"")]
    [InlineData("Fix, then ship", "\"Fix, then ship\"")]                              // comma stays inside quotes
    [InlineData("", "\"\"")]
    public void Cell_QuotesAndNeutralisesFormulas(string input, string expected) =>
        Assert.Equal(expected, CsvHelper.Cell(input));

    [Fact]
    public void Cell_FormatsNullsDatesAndNumbersInvariantly()
    {
        Assert.Equal("\"\"", CsvHelper.Cell(null));
        Assert.Equal("\"2026-12-04\"", CsvHelper.Cell(new DateTime(2026, 12, 4, 15, 30, 0)));
        Assert.Equal("\"2.5\"", CsvHelper.Cell(2.5m));
    }
}

public class ColorHelperTests
{
    [Fact]
    public void Badge_PicksReadableText_AndRefusesAnythingButHex()
    {
        Assert.Equal("background-color:#FFC107;color:#1d1c1a", TaskFlow.Helpers.ColorHelper.BadgeStyle("#FFC107")); // yellow: dark text
        Assert.Equal("background-color:#2e5e4e;color:#ffffff", TaskFlow.Helpers.ColorHelper.BadgeStyle("#2e5e4e")); // pine: white text
        // Goes into a style attribute: anything else falls back to grey.
        Assert.StartsWith("background-color:#7b766d;", TaskFlow.Helpers.ColorHelper.BadgeStyle("red;background-image:url(x)"));
        Assert.StartsWith("background-color:#7b766d;", TaskFlow.Helpers.ColorHelper.BadgeStyle(null));
    }
}

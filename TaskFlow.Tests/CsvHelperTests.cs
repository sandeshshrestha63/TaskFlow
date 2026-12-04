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

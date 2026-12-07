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

public class LogoFileTests
{
    // The logo's type comes from its bytes: a script renamed to .png, or an SVG, is refused.
    [Theory]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0 }, ".png")]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0, 0, 0, 0, 0, 0, 0, 0 }, ".jpg")]
    [InlineData(new byte[] { (byte)'R', (byte)'I', (byte)'F', (byte)'F', 1, 2, 3, 4, (byte)'W', (byte)'E', (byte)'B', (byte)'P' }, ".webp")]
    [InlineData(new byte[] { (byte)'<', (byte)'s', (byte)'v', (byte)'g', (byte)' ', (byte)'o', (byte)'n', (byte)'l', (byte)'o', (byte)'a', (byte)'d', (byte)'=' }, null)]
    [InlineData(new byte[] { 0x89, 0x50 }, null)]
    public void ImageExtension_FromContent(byte[] head, string? expected) =>
        Assert.Equal(expected, TaskFlow.Helpers.FileHelper.ImageExtension(head));
}

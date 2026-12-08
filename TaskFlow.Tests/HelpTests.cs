using TaskFlow.Controllers;
using Xunit;

namespace TaskFlow.Tests;

public class HelpTests
{
    private static string Guide()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "USER_GUIDE.md"))) dir = dir.Parent;
        return File.ReadAllText(Path.Combine(dir!.FullName, "USER_GUIDE.md"));
    }

    [Fact]
    public void ToHtml_NestsListsAndKeepsParagraphsWithTheirItem()
    {
        var html = HelpController.ToHtml(new[]
        {
            "Intro with **bold**, `code` and [a link](#tasks).",
            "- One",
            "  - One A",
            "    1. Step",
            "",
            "  Back under One",
            "- Two <script>",
            "",
            "After"
        });
        Assert.Equal(
            "<p class=\"\">Intro with <strong>bold</strong>, <code>code</code> and <a href=\"#tasks\">a link</a>.</p>"
            + "<ul><li>One<ul><li>One A<ol><li>Step</li></ol></li></ul><p class=\"mt-1 mb-1\">Back under One</p></li>"
            + "<li>Two &lt;script&gt;</li></ul><p class=\"\">After</p>", html);
    }

    [Fact]
    public void ToHtml_OnlyLinksAnchorsAndWebAddresses()
    {
        Assert.DoesNotContain("href", HelpController.ToHtml(new[] { "[x](javascript:alert(1))" }));
        Assert.Contains("target=\"_blank\"", HelpController.ToHtml(new[] { "[Khalti](https://khalti.com)" }));
    }

    [Fact]
    public void EveryHelpButtonPointsAtASectionOfTheGuide()
    {
        var html = string.Join(" ", HelpController.Sections(Guide()).Select(s => s.Id + " " + s.Html));
        var pages = new[] { ("Project", "Roadmap"), ("Project", "Index"), ("EmployeeTask", "Templates"), ("EmployeeTask", "Calendar"),
            ("EmployeeTask", "Details"), ("Sprint", "Details"), ("Notification", "Index"), ("Dashboard", "Index"), ("User", "Index"),
            ("Company", "Billing"), ("Company", "Index") };
        foreach (var (c, a) in pages)
        {
            var anchor = HelpController.AnchorFor(c, a);
            Assert.True(HelpController.Sections(Guide()).Any(s => s.Id == anchor) || html.Contains($"id=\"{anchor}\""), $"{c}/{a} -> #{anchor} not in the guide");
        }
    }

    [Fact]
    public void Slug_MatchesTheGuidesOwnLinks()
    {
        Assert.Equal("dependencies-waits-on", HelpController.Slug("Dependencies (\"waits on\")"));
        Assert.Equal("task-list-calendar-and-timesheet", HelpController.Slug("Task list, calendar and timesheet"));
    }
}

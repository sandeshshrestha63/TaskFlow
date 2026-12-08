using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Constants;
using TaskFlow.Data;
using TaskFlow.Interfaces;

namespace TaskFlow.Controllers
{
    // Help & support: USER_GUIDE.md (copied next to the app at build) shown inside TaskFlow, one card per "## " section.
    [Authorize]
    public class HelpController : BaseController
    {
        public record HelpSection(string Title, string Id, string Html);

        // Read and converted once per app start; the guide only changes with a new release.
        private static readonly Lazy<List<HelpSection>> Guide = new(() =>
        {
            var file = Path.Combine(AppContext.BaseDirectory, "USER_GUIDE.md");
            return System.IO.File.Exists(file) ? Sections(System.IO.File.ReadAllText(file)) : new();
        });

        private readonly IConfiguration _config;

        public HelpController(ICurrentUserServices currentUser, AppDbContext db, IConfiguration config) : base(currentUser, db) => _config = config;

        public async Task<IActionResult> Index()
        {
            // Admin and SuperAdmin chapters only for the people who have those pages.
            ViewBag.Sections = Guide.Value.Where(s =>
                (s.Id != "for-company-admins" || IsCompanyAdmin) && (s.Id != "for-the-superadmin" || IsSuperAdmin)).ToList();
            ViewBag.SupportEmail = _config["App:SupportEmail"];
            ViewBag.SupportPhone = _config["App:SupportPhone"];
            // Who to ask inside the company: its active admins.
            var admins = IsSuperAdmin ? new() : await _db.Users
                .Where(u => u.CompanyId == CompanyId && u.IsActive && _db.UserRoles.Any(ur => ur.UserId == u.Id
                    && _db.Roles.Any(r => r.Id == ur.RoleId && r.Name == Roles.CompanyAdmin)))
                .Select(u => new { u.FullName, u.Email }).ToListAsync();
            ViewBag.Admins = admins.Select(a => (Name: a.FullName ?? a.Email ?? "", Email: a.Email ?? "")).ToList();
            return View();
        }

        // The guide section that explains a page, for the ? button in the top bar.
        public static string AnchorFor(string controller, string action) => (controller, action) switch
        {
            ("Project", "Roadmap") => "roadmap-and-milestones",
            ("Project", _) => "projects",
            ("EmployeeTask", "Templates") => "task-templates",
            ("EmployeeTask", "Index" or "Calendar" or "Timesheet") => "task-list-calendar-and-timesheet",
            ("EmployeeTask", _) => "tasks",
            ("Sprint", _) => "sprints-and-the-board",
            ("Notification", _) => "notifications",
            ("Dashboard", _) => "dashboard",
            ("CompanyAdmin" or "User" or "Employee" or "TaskStatus" or "TaskPriority", _) => "for-company-admins",
            ("Company", "Billing" or "Plans" or "Invoice" or "Receipt") => "plans-and-billing",
            ("Company", _) => "for-the-superadmin",
            _ => ""
        };

        // Splits the guide at "## " headings (the intro and its contents list before the first one are skipped).
        public static List<HelpSection> Sections(string markdown)
        {
            var result = new List<HelpSection>();
            string? title = null;
            var body = new List<string>();
            void Flush() { if (title != null) result.Add(new HelpSection(title, Slug(title), ToHtml(body))); }
            foreach (var line in markdown.Replace("\r", "").Split('\n'))
            {
                if (line.StartsWith("## ")) { Flush(); title = line[3..].Trim(); body = new(); }
                else if (title != null) body.Add(line);
            }
            Flush();
            return result;
        }

        // GitHub-style heading id, so the guide's own "#..." links keep working.
        public static string Slug(string heading) =>
            Regex.Replace(new string(heading.ToLowerInvariant().Where(c => char.IsLetterOrDigit(c) || c == ' ' || c == '-').ToArray()), " ", "-");

        // The Markdown the guide uses: ### headings, nested - and 1. lists (by indent), paragraphs, ---, **bold**, `code`, [links](...).
        // shortcut: not a full Markdown parser (no tables, code blocks or quotes); add Markdig if the guide starts using those.
        public static string ToHtml(IEnumerable<string> lines)
        {
            var html = new StringBuilder();
            var open = new Stack<(int Indent, string Tag)>();
            void CloseTo(int indent) { while (open.Count > 0 && open.Peek().Indent > indent) html.Append($"</li></{open.Pop().Tag}>"); }

            foreach (var raw in lines)
            {
                if (raw.Trim().Length == 0) continue;
                int indent = raw.Length - raw.TrimStart().Length;
                var text = raw.Trim();
                var item = Regex.Match(text, @"^(-|\d+\.) (.*)$");
                if (text.StartsWith("### "))
                {
                    CloseTo(-1);
                    html.Append($"<h5 id=\"{Slug(text[4..])}\" class=\"mt-4\">{Inline(text[4..])}</h5>");
                }
                else if (text == "---") { CloseTo(-1); html.Append("<hr>"); }
                else if (item.Success)
                {
                    string tag = item.Groups[1].Value == "-" ? "ul" : "ol";
                    CloseTo(indent);
                    if (open.Count > 0 && open.Peek().Indent == indent && open.Peek().Tag != tag) CloseTo(indent - 1);
                    if (open.Count > 0 && open.Peek().Indent == indent) html.Append("</li><li>");
                    else { open.Push((indent, tag)); html.Append($"<{tag}><li>"); }
                    html.Append(Inline(item.Groups[2].Value));
                }
                else
                {
                    CloseTo(indent - 2);   // an indented line continues the list item whose text starts at or before it
                    html.Append($"<p class=\"{(open.Count > 0 ? "mt-1 mb-1" : "")}\">{Inline(text)}</p>");
                }
            }
            CloseTo(-1);
            return html.ToString();
        }

        private static string Inline(string text)
        {
            var s = WebUtility.HtmlEncode(text);
            s = Regex.Replace(s, "`([^`]+)`", "<code>$1</code>");
            s = Regex.Replace(s, @"\*\*(.+?)\*\*", "<strong>$1</strong>");
            // Links: in-guide anchors and web addresses only.
            s = Regex.Replace(s, @"\[([^\]]+)\]\((#[^)\s]+|https?://[^)\s]+)\)", m =>
                m.Groups[2].Value.StartsWith("#") ? $"<a href=\"{m.Groups[2].Value}\">{m.Groups[1].Value}</a>"
                    : $"<a href=\"{m.Groups[2].Value}\" target=\"_blank\" rel=\"noopener\">{m.Groups[1].Value}</a>");
            return s;
        }
    }
}

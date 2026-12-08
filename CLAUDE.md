# TaskFlow: handoff notes

Read this first in a new session. `PLAN.md` holds the full done/not-done checklist; `README.md` covers setup and configuration.

## What we are building

TaskFlow is a task and sprint tool for many companies at once, similar to Azure Boards or Jira. One installation serves every company. Each company has its own projects, backlog, sprints, Kanban board, burndown, velocity, timesheet, calendar and audit log, and its own web address (`lumbini.localhost`).

- **Roles:**
  - The **SuperAdmin** manages companies and decides which features each company gets.
  - A **CompanyAdmin** manages the company's people and their permissions.
  - **Employees** do the work.
- **Goal now:** finish polish and get it ready to host for real companies.

## Stack and layout

ASP.NET Core 8 MVC with Razor Pages Identity, EF Core and SQL Server Express (`.\SQLEXPRESS`, database `TaskFlowDB`), Bootstrap 5 and jQuery. SignalR handles live updates.

- `TaskFlow/`: the app.
  - Controllers, Services, Models, Views, `Areas/Identity/Pages/Account` (login, 2FA, Google, Profile).
  - `Identity/AppSignInManager.cs` is the one sign-in gate.
  - `Program.cs` holds the middleware: company address, required admin 2FA, CSP.
- `TaskFlow.Tests/`: xUnit with in-memory SQLite and Moq. 145 tests, all passing.
- `tools/backup-db.ps1`: nightly database backup.
- **Run it:** `cd TaskFlow && dotnet run`. It serves http://localhost:5258; use `--launch-profile https` for https://localhost:7159. Development applies migrations on start.
- **Test it:** `dotnet test`.

## Rules that must not break

- **Company isolation.**
  - Every company table has `CompanyId` and a global filter (`FilterByCompany` in `AppDbContext`). SaveChanges also refuses rows from another company.
  - A new company table needs `FilterByCompany<T>`. A test fails if it's missing.
- **Security.**
  - CSP uses a nonce. Inline `<script>` needs the nonce; no inline `onclick`.
  - Confirmations use `data-confirm` and the `tfConfirm` dialog in `wwwroot/js/site.js`, never `alert()` or `confirm()`.
  - Antiforgery is global. AJAX sends the `RequestVerificationToken` header.
- **Times.** Times are stored in UTC. Show them with `CurrentUser.Local(utc)`, which is available in every view, never raw. SuperAdmin pages stay in UTC because the SuperAdmin has no company.
- **Theme.** Use the CSS variables in `wwwroot/css/theme.css` (`--surface`, `--ink`, `--pine`...), never fixed colours, so dark mode works.

## How the owner wants work done

- Keep code minimal. Extend existing classes and services; don't add new interfaces or classes when one already fits.
- **Commits.**
  - Commit or push only when asked.
  - Messages are short and human-style, using the owner's wording when they give one.
  - No `Co-Authored-By` line.
- **Data safety.**
  - Never test against the real `TaskFlowDB`.
  - Restore a copy (`BACKUP DATABASE ... COPY_ONLY`, then restore as `TaskFlowDB_UiTest`) and drop it afterwards.
  - Back up the real database before every migration. Backups go in `C:\Program Files\Microsoft SQL Server\MSSQL15.SQLEXPRESS\MSSQL\Backup\`.
- **Migrations.** Run them in this order:
  1. `dotnet build -c Release`
  2. `dotnet ef migrations add Name --no-build --configuration Release`
  3. Build Release again.
  4. `dotnet ef database update --no-build --configuration Release`
- **Logins.** Don't try SuperAdmin logins on the real database; the owner changed that password. Ask the owner for a company admin login to test with.
- **Files.** Edit `PLAN.md` with the Edit tool or sed only. PowerShell `Set-Content` corrupts its ✅ characters.
- **Builds.** If the build output is locked by the running app, build to a temp folder (`-o $TEMP/tfcheck`).
- **User guide.** Every new or changed feature gets a how-to section in `USER_GUIDE.md`, written for end users, with exact button names from the views. It is part of done, like tests. The guide is also the in-app Help page (`HelpController`), so keep its `## ` headings stable or update `HelpController.AnchorFor`.
- **Replies.** Keep them short and in plain words. Before finishing, verify changes with tests and, for UI changes, a look in light mode, dark mode and at phone width.

## Where things live

- **Task rules** (create, edit, status, time, comments, hierarchy, roll-up) live in `Services/TaskService.cs`. The sprint board uses it too.
- **Audit log entries** come from `Audit(...)` in `Controllers/BaseController.cs`.
- **Constants:**
  - Permission codes: `Constants/Constants.cs`. Each code is also a policy.
  - Claims (CompanyId, TimeZone, Theme, TwoFactorRequired): `CustomClaims` in the same file.
- **Helpers:**
  - Badge colours with readable text: `Helpers/ColorHelper.cs`.
  - Work item levels and looks: `Helpers/EnumValues.cs`.
  - CSV export: `Helpers/CsvHelper.cs`.
- **Theme:**
  - The `<head>` script that picks the theme before paint: `Views/Shared/_ThemeScript.cshtml`.
  - Shared paging: `_Pager.cshtml`.
- **Company address:** `Company.SubdomainFromHost`, plus the middleware in `Program.cs` that puts the host's company in `HttpContext.Items[Company.HostItemKey]`.
- **First SuperAdmin:** `SeedData/IdentitySeeder.cs` creates it (only on an empty database).

## Testing tips

- **Company addresses:** `*.localhost` resolves to this machine, so `curl http://noble.localhost:5258/...` works without any hosts-file change.
- **Screenshots:** headless Edge (`msedge --headless --screenshot`) works on Windows, but `--dump-dom` prints nothing there. Render the result onto the page and screenshot it instead.
- **Rate limit:** login is limited to 20 requests a minute per IP. Scripts that sign in repeatedly get 429s, so pause between runs.
- **Owner's email:** a privacy hook blocks commands that contain it. Find users by role instead, or rename them in a database copy.

## Known gaps (not bugs yet, but will matter)

- **Attachments and company logos live on local disk** (`AttachmentSettings:StorageRoot`). They need persistent storage; `tools/backup-db.ps1` now zips them with the nightly backup.
- **Behind a reverse proxy** (Cloudflare, Azure, Docker), set `App:BehindProxy=true`, or the login rate limit and link scheme see the proxy. Plain IIS doesn't need it.
- **Notification email links** need `App:PublicUrl`. Without it, the emails have no link.

## Where it stands (2026-12-07)

Committed up to the billing work (by the owner). Uncommitted since then: Khalti and eSewa online payments, the audit fixes, and invoices (migrations `AddKhaltiPending`, `AddEsewaAndInvoices`, `AddCompanyTaxNumber` and `AddAnnouncements`, all applied to the real database), seller details and VAT on invoices and receipts, automatic invoices (`Billing:AutoInvoiceDays`), the company data export (Company Settings → Download all data), self-service plan change (Billing → Change plan), owner emails (`Billing:NotifyEmail`), personal data requests (Users → Personal data), company sign-up (`App:AllowSignup`, off by default), announcements (SuperAdmin → Announcements; migration `AddAnnouncements`), leave on the Calendar (taken out of sprint capacity), saved Tasks filters in the sidebar, a project Roadmap with milestones (migration `AddLeaveFiltersMilestones`, applied), the in-app Help & support page, keyboard shortcuts (press ?), custom task fields (Company Settings; migration `AddCustomTaskFields`, applied), and file backups in `tools/backup-db.ps1`. Khalti and eSewa are off until their `SecretKey` is set. Both were tested end to end against local fakes, not the real sandboxes. Shared payment logic lives in `Services/PaymentRecorder.cs`. Note: `Plan` is a reserved word in T-SQL; quote it as [Plan] in hand-written SQL.

Recently finished:
- two-factor sign-in (required for admins), Google sign-in for existing users;
- light, dark and system theme, saved per account;
- audit log with filters and CSV export;
- work item hierarchy (Epic > Feature > Story/Bug > Task) with roll-up and a backlog tree;
- the themed confirm dialog and restyled toasts;
- company web addresses (subdomains), a company logo (sidebar, sign-in page, favicon);
- redesigned sign-in pages.
- task checklists, labels and "waits on" links between tasks.

## What's next

**The owner needs to do these (ask before assuming):**
1. Restart the app and set up two-factor for admin accounts.
2. Test on a real phone: the sign-in page, board swipe, "Move to", dark mode, dialogs.
3. Google sign-in: create OAuth credentials (steps are in the README). On the Branding page, leave the logo empty to avoid Google's review.
4. Hosting: IIS on a Windows server is the plan; the README has the guide. They need a domain, wildcard DNS and a wildcard certificate.
5. REST API: on hold until it's clear who uses it (mobile app or integrations).
6. AutoMapper 12.0.1 advisory: the owner said to leave it for now.

**Decided against:** a "Go to my company" lookup on the main login. It would reveal which company an email belongs to. People reach their company address from the links in their emails, and bookmark it.

**Feature ideas:** the offered list is done. Errors go to the Windows Event Viewer and `/health` exists (README → Monitoring). Still worth doing before going live: a full audit pass. Ask the owner for new ideas.

# TaskFlow plan

Legend: ✅ done · 🟡 partly done · ⬜ not started

## A. Multi-company (one database, shared tables, `CompanyId` per row)

Do these in order. Each step ships on its own.

1. ✅ **Lock the doors**: login required everywhere, the 5 unprotected controllers fixed, secrets out of source control, account lockout, public Register page removed.
   *Done when:* every page except login sends a logged-out user to the login page.
2. ✅ **Current company**: extend the existing `ICurrentUserServices` (it already has `CompanyId`) with an "is SuperAdmin" check. No new service.
3. ✅ **`CompanyId` on every company-owned table**: `Sprint`, `ProjectMember`, `TaskComment`, `TaskActivity`, `EmployeeTaskAttachment`. A migration copies the value from the parent row, and `CompanyId` gets an index.
4. ✅ **Automatic isolation**: EF Core global query filters on `CompanyId`, and `SaveChanges` blocks writes to other companies' rows. Off for the SuperAdmin and before login. Identity users (`AspNetUsers`) aren't filtered; the Users screen filters them in code.
   *Done when:* changing an id in the URL to another company's record returns "not found".
5. ✅ **Check IDs that come from forms**: on save, every reference to a company-owned table must point to a row the user's company can see. Done once in `AppDbContext`, not per controller.
6. ✅ **Company onboarding**: the company and its default statuses/priorities save in one transaction, then the page goes straight to "create its first Admin" (existing User screen, no duplicated code). Default permissions come with step 8.
7. ✅ **Company lifecycle**: login refuses inactive users and companies; deactivating logs the company's users out within a minute. Delete is now Deactivate (POST + antiforgery), a soft delete using the existing `IsActive`; Edit reactivates.
8. ✅ **Roles and permissions, two levels** (see section B). SuperAdmin → Companies → Permissions sets what each company can use (its Admins get all of it); company Admin → Users → Permissions sets what each Employee can use, within that. New employees start with the defaults. Stored in `RolePermissions (CompanyId, Role, UserId, Permission)`; claims refresh every minute.
9. ✅ **Company Admin self-service**: Company Settings page (own company details), activate/deactivate users (deactivated users are logged out within a minute). Employees, statuses and priorities already existed. Not done: project roles stay a shared list for all companies.
10. ✅ **SuperAdmin console**: the company list shows users, projects, tasks, last activity and status. Skipped: "view as company".
11. ✅ **Per-company uniqueness and files**: checked, no change needed. Nothing is unique across companies except company names; files live outside `wwwroot` and downloads/deletes check the company. Not done: duplicate status/priority/project names *within* one company are still allowed.
12. ✅ **Isolation tests**: two companies in SQLite. A company user sees and saves only their own rows, can't reference other companies' rows, and every table with `CompanyId` must have the company filter (fails if a future table forgets it). Permission tests cover the two levels and per-employee claims.

Later, only if needed: companies signing themselves up, billing and plan limits, a subdomain per company, a separate database per company.

## B. Roles and permissions

| Role | Scope | Can configure |
|---|---|---|
| SuperAdmin | Companies and users (no company work pages) | What each company can use |
| Admin (CompanyAdmin) | Own company, everything the SuperAdmin allows | What each Employee can use, within the company's set |
| Employee | Own company, what their Admin gave them (within the company's set) | Nothing |

- ✅ 8 permissions (`Constants.Permissions`): Projects View/Manage, Members Manage, Sprints View/Manage, Tasks View/Manage, Settings Manage
- ✅ `RolePermissions` table: company-level rows (SuperAdmin) and per-employee rows (company Admin)
- ✅ Screens: SuperAdmin → Companies → Permissions; Admin → Users → Permissions per employee
- ✅ New companies get every feature; new employees get the defaults
- ✅ Enforced on the server (one policy per permission) and in the menu
- ✅ Changes apply within a minute, no re-login
- ✅ Employees can never exceed the company's set; Admins can't be locked out of Users/Permissions/Settings
- ✅ Tests for the check, the two levels and per-employee claims
- ✅ Create/Edit/Delete buttons hidden when the user lacks the permission
- Later: logging permission changes, custom roles, project-level permissions through `ProjectRole`, per-company project roles

## 1. Quick fixes (do next)
- ✅ Open redirect: `Url.IsLocalUrl` in `EmployeeTaskController` Create and Edit
- ⬜ Change the leaked passwords (SQL `sa`, `admin@taskflow.com`): still in git history (user action)
- ⬜ AutoMapper 12.0.1: 3 high-severity advisories (stack overflow on deeply nested input). Fixed only in 15.1.4 / 16.3.0, which need a license key. **Decision (2026-12-03): leave it for now** (mapped models are flat, low real risk). Options later: license and upgrade, or replace with hand-written mapping (29 call sites)
- ✅ Notifications no longer error for users without an employee record (SuperAdmin)
- ✅ Removed the `RefreshSignInAsync` call in Login that logged an error
- ✅ Create/Edit/Delete buttons hidden without the permission (`tf-permission` tag helper, 30 buttons)

## C. Clean up what exists
- ✅ Real TaskCount, ActiveSprintCount and Progress on project details
- ✅ Success/error messages: the 8 that used unread keys (`SuccessMessage`/`ErrorMessage`) now show
- ✅ Removed the empty `TaskController` and its unused `EmployeeAccess` policy
- ✅ Duplicate status/priority/project names blocked within one company
- ✅ Fixed: priority Edit checked statuses instead of priorities for "at least one default"

## D. Finish sprints
- ✅ Backlog and assigning tasks to sprints
- ✅ Start Sprint button (Planning → Active), only one active sprint per project
- ✅ Complete Sprint button: unfinished tasks (not Completed/Cancelled) go to the backlog or a Planning sprint; Edit can no longer set Completed directly
- ✅ Removed the empty Activity, Files and Reports tabs (reports come with section F)

## E. Azure Boards core
- ✅ Kanban board: Board tab on each sprint, one column per active status, drag-and-drop (needs Tasks.Manage); status changes from the sprint page are now logged in the task's activity
- ✅ Parent/child tasks: Parent Task on create/edit (no loops), parent and sub-tasks on the task page
- ✅ Story points and remaining hours on tasks (create/edit/details), on board cards, and sprint totals (points done / total, remaining hours excluding completed and cancelled), updated live on board moves
- ✅ Capacity: per member, daily hours × working days left vs. assigned remaining hours, with "Over capacity" (weekend chosen per company in Company Settings)
- ✅ Backlog ordering: Move up / Move down buttons (keyboard friendly, no drag-and-drop)
- ✅ Search and filters on the Tasks list: search title and description; filter by assignee, status, priority and project

## F. Reports
- ✅ Sprint burndown (sprint overview; points, or tasks when no points; from CompletedDate)
- ✅ Velocity (project overview; completed points per finished sprint, last 6)
- ✅ Dashboard "Active Projects" is real (was hardcoded 0); CompletedDate now set/cleared on every status change, old data backfilled
- ✅ Removed dead Analytics/Calendar/My Profile links

## G. Account and notifications
- ✅ In-app notifications
- ✅ Change password page (user menu)
- ✅ Admin "Reset password" for users who forgot theirs (no email needed); removed dead Forgot-password/Resend-confirmation links
- ✅ Configurable SMTP (Gmail or any server, `Email` settings) and "Forgot your password?" by email (hidden until configured)
- ✅ Email copies of every in-app notification (background, failures only logged; off with `Email:SendNotifications=false`)
- ✅ Email confirmation: new accounts get a confirm link (Users list shows "Not confirmed"); changing your own email only takes effect from the link sent to the new address
- ✅ Mentions: "Notify people" picker on the comment form sends a "You were mentioned" notification (and email when configured); fixed crash when commenting on an unassigned task

## H. Production readiness
- ✅ Errors: friendly error page with a reference id (built-in exception handler + default logging; no extra logging library)
- ✅ Pagination: Tasks list (25 per page, keeps filters); notifications capped at latest 100
- ✅ Login and Access Denied pages styled (were unstyled); Razor Pages now work with the main layout
- ✅ Migrations run only in Development; production uses an EF migrations bundle as a deploy step (README)
- ✅ README and GitHub Actions CI (build + tests)
- ⬜ Deployment target (IIS, Azure, Docker...): needs a hosting decision

## I. Next features
- ✅ Per-employee email on/off ("Also email me my notifications" switch on the Notifications page)
- ✅ Paging for Projects and Users (shared `_Pager` partial; Users paged in the database)
- ✅ SuperAdmin "View as" a company: read-only (company filter on, every write refused in AppDbContext), banner with Exit
- ✅ Permission changes logged (who, when, what was allowed/removed), shown under "Recent changes" on both Permissions pages
- ✅ Project roles per company: built-in roles shared, each company can add/delete its own (Admin → Project Roles)
- ✅ Live updates (SignalR, built in): bell count refreshes on new notifications; board cards and sprint counters update when someone else moves a task
- ✅ Work item types (Task, Bug, Story, Feature, Epic): chosen on the task form, badge on list/board/details, filter on the Tasks list
- ⏸ Move task logic out of `EmployeeTaskController` into a service: deferred on purpose (no user-facing gain, touches the busiest code); do it when a feature needs that logic elsewhere, e.g. an API

## J. Gaps closed
- ✅ Log time on the task page (adds to Actual, lowers Remaining, recorded in history)
- ✅ Hourly due-date reminders: "due tomorrow" and "overdue", once per task, via the normal notifications (bell, live, email)
- ✅ SignalR and toastr served from wwwroot/lib (toastr pinned to 2.1.4 instead of "latest" from a CDN)
- ✅ Blocked actions (company checks, read-only View as) show their reason with a 403 instead of the generic error page

## K. Bigger features
- ✅ Export the Tasks list to CSV (same filters as the list; formula injection neutralised)
- ✅ Team workload on the company dashboard: every employee with open tasks, overdue and remaining hours
- ✅ Calendar: month view of tasks by due date (menu → Calendar), overdue in red, completed struck through
- ⬜ REST API: waiting on who will use it (mobile app, integrations) to pick authentication and endpoints

## L. Polish
- ✅ Time zone per company (Company Settings, default Asia/Kathmandu): "today", overdue, completed-today, burndown days, calendar, greetings and reminders all use the company's local date
- ✅ Board keyboard access: "Move to" dropdown on each card (same server action as dragging)
- ✅ Time entries + weekly Timesheet (menu → Timesheet; admins see everyone, others themselves). Hours logged before this change only exist as task totals
- ✅ Scheduled backups: tools/backup-db.ps1 + Task Scheduler instructions in the README (keeps 14 days, never deletes manual backups); also zips the attachments and logos folder, with restore steps

## M. Design and security
- ✅ New look: IBM Plex type, pine accent on warm paper, flat cards, light sidebar (theme.css loads last over site/Dashboard css)
- ✅ Content-Security-Policy with a per-request nonce on inline scripts; no inline event handlers (data-confirm / data-autosubmit in site.js)
- ✅ Antiforgery on every MVC POST (jQuery sends the token as a header), HttpOnly + HTTPS-only cookies, security headers, no Server header
- ✅ Per-IP rate limit on login / forgot / reset password (20 a minute), reset links expire after 2 hours
- ✅ Fixed: stored XSS in confirm dialogs and toasts, open redirect via Referer, notifications readable/markable by other employees, Host-header poisoning of reset links (AllowedHosts required in Production), claims dump at /Home/Debug
- ✅ Two-factor sign-in (authenticator app + recovery codes), per user from the user menu; admin password reset turns it off
- ✅ "Continue with Google" for existing users (linked by Google-verified email), shown only when configured
- ✅ One deactivation check for every sign-in path (AppSignInManager)
- ✅ Admins can change an employee's email (login moves with it; taken addresses refused)
- ✅ Last old-style pages restyled; broken Employee View/Delete buttons removed (deactivate under Users instead)
- ✅ Task changes (create, edit, status, time, comments) moved to TaskService; the sprint board uses the same status rules; form ids checked against the company
- ✅ Profile page (user menu): own name and email; phone-width pass on lists, dashboards and project/sprint pages
- ✅ Two-factor required for admins (CompanyAdmin, SuperAdmin): sent to set it up until they do; they can't turn it off
- ✅ Work item hierarchy Epic > Feature > Story/Bug > Task enforced on new links; type badges; sub-item roll-up; board filter by type
- ✅ Sprint board on phones: one column at a time (swipe), "Move to" menu on each card
- ✅ Roll-up counts every level under an Epic/Feature; backlog shown as a tree (moves stay among siblings)
- ✅ Audit log (sidebar, for company admins and the SuperAdmin): user added/deactivated/reactivated, password resets, renames and email changes, company created/edited/deactivated/viewed, settings and permission changes
- ✅ Light / dark / system theme from the user menu; saved on the account so it follows the person to every device
- ✅ Audit log filters (search, done by, person, dates) and CSV export of the filtered list
- ✅ Coloured badges pick readable dark/white text and only accept #rrggbb; colour pickers warn when a colour vanishes in light or dark mode
- ✅ Own confirm dialog (themed, light/dark) replaces every browser confirm() popup; focus starts on Cancel
- ✅ Company web addresses (lumbini.localhost / lumbini.<domain>): set by the SuperAdmin; only that company's people can sign in there; see README
- ✅ Stored times (activity, created/completed dates, notifications, permission changes) shown in the company's time zone everywhere (`CurrentUser.Local`)
- ✅ Toast messages restyled like the confirm dialog (card, coloured icon, close button, progress bar), light and dark
- ✅ Company logo (Company settings, PNG/JPEG/WebP up to 512 KB, type checked from the file's bytes): in the sidebar (with the company name beside a square icon; wide logos alone), on the company's sign-in page and as the browser tab icon (TaskFlow icon otherwise); stored under `<StorageRoot>/companies/{id}/`
- ✅ Signed-out pages redesigned: brand panel (TaskFlow pitch, or the company's logo and name on its address) beside the form; show/hide password; phones get the form only
- ✅ Emails link to the company's own address: welcome, password reset and email confirmation; notification emails get an "Open in TaskFlow" link to the task or project (needs `App:PublicUrl`)
- ✅ Public privacy page (`/Home/Privacy`, needed for Google sign-in), linked from the sign-in pages
- ✅ IIS deployment guide in the README; `App:BehindProxy` turns on forwarded headers for Cloudflare/Azure/Docker
- ✅ Task checklists (steps on the task page, "3/5" on board cards), labels (coloured by name, on the form, list, board and task page, with filters on the list and the board) and "waits on" links between tasks (🔒 on the board and list, loops refused, the assignee is told when the last blocker is completed)
- ✅ Dependencies: links and checklist update in place (no page reload), 🔒 tooltip "Waits on: ...", "Blocked only" filter on the task list and board, a confirm before moving or changing a blocked task
- ✅ Clickable project rows and sprint cards; `USER_GUIDE.md` (how to use every feature)
- ✅ Clickable task rows, backlog cards and dashboard items (fixed: company dashboard activity linked to task 0); "Watch" a task (watchers get status, completion, comment, due date and priority updates)
- ✅ Weekly summary email (Monday from 8:00 company time: own overdue / due this week / other open tasks; team overview for admins; same opt-out switch as notification emails)
- ✅ Reports page for company admins (done per person per week, hours per project, days from created to done, overdue at week end; 4-26 weeks, per project, CSV each)
- ✅ Repeating tasks (every working day / week / 2 weeks / month): completing one creates the next with a fresh checklist; never starts overdue; the repeat moves to the new task
- ✅ Task templates: Save as template (a task and everything under it) and From template on the backlog / Templates page
- ✅ Sprint retrospective tab (went well / to improve / actions), board column limits (Task Status → Board limit; column turns amber when over), bulk edit on the task list (status, assignee, add/remove label)
- ✅ Fixed: saving a task with an empty description crashed (Create and Edit); an empty confirm dialog on "Update Status" for tasks that aren't blocked
- ✅ `/health` for uptime monitors; README Monitoring section (errors in the Windows Event Viewer)
- ✅ Timer on tasks (start/stop, top-bar clock, logs rounded time), picture and PDF previews for attachments (served inline only when the bytes really are one), search also finds labels and comments
- ✅ Plans managed by the SuperAdmin (Plans page: limits, monthly/yearly price, currency per plan), own limits per company, 14-day trial, payments recorded by hand with receipts, billing timeline, reminder emails and banner, 7 grace days then read-only (same guard as View as); Usage page with billing overview; Getting started checklist on a new company's dashboard
- ✅ Khalti online payments (Pay with Khalti on the company's Billing page; verified with Khalti's lookup; pending payments re-checked on Billing and hourly; recorded once; refused if under the price; works while read-only). Off until Khalti:SecretKey is set
- ✅ Audit fixes: lockout on the "not allowed" sign-in path, attachment delete order, Khalti timeouts, a unique index against double-recorded online payments, month-end repeats, income per company month, dead code removed
- ✅ eSewa online payments (ePay v2 signed form, confirmed with eSewa's status API, re-checked hourly; shares PaymentRecorder with Khalti). Off until Esewa:SecretKey is set; production status URL still to confirm with eSewa
- ✅ Announcements (SuperAdmin → Announcements: banner for all companies or one, from/until in UTC, info or warning, End now; people close it per browser; migration AddAnnouncements)
- ✅ Company sign-up (App:AllowSignup; /Identity/Account/Signup: company + defaults + first admin + trial of Billing:SignupPlan or the cheapest plan; 5/hour per IP, honeypot, main address only, owner email)
- ✅ Personal data requests (Users → Personal data on deactivated people: download their data; remove personal data, work kept as "Former employee N")
- ✅ Owner emails (Billing:NotifyEmail): online payment, plan change, data download
- ✅ Self-service plan change (Billing → Change plan: limits now, price from the next payment, open invoices cancelled; refused when people/projects don't fit, during a pending online payment, for unbilled companies and own deals)
- ✅ Leave (Calendar → Leave: own leave, admins for anyone; "Away" lines on the calendar; taken out of sprint capacity; in data export and personal data removal)
- ✅ Saved filters (Tasks → Save filter; up to 10 per person, in the sidebar under Tasks; stored on Employee.SavedFilters)
- ✅ Project roadmap and milestones (Project → Roadmap: Epics and Features from start to due date with roll-up progress, late in red, today line; milestones stored on Project.Milestones). Migration AddLeaveFiltersMilestones
- ✅ Help & support page (USER_GUIDE.md shown in the app, topics by role, search, ? button per page, support box: company admins + App:SupportEmail/SupportPhone)
- ✅ Keyboard shortcuts (/ or Ctrl K search, N new task, G then D/T/P/C/S/H, ? shows the list; only sidebar links you have)
- ✅ Custom task fields (Company Settings: Text, Number, Date, Choice, up to 15; on the task form, task page, Tasks CSV, company export; copied by repeats; removing a field deletes its values). Migration AddCustomTaskFields
- ✅ Company data export (Company Settings → Download all data: ZIP of CSVs + attachments; works while read-only; audited)
- ✅ Automatic invoices (Billing:AutoInvoiceDays before a trial or paid period ends; hourly job; once per due date; not while one is open or after a cancel)
- ✅ Seller details and VAT on invoices and receipts (Billing:Seller:* and Billing:VatPercent settings; prices include VAT) and a company PAN/VAT number (migration AddCompanyTaxNumber)
- ✅ Invoices before payment (SuperAdmin: Send invoice / Cancel; company: Invoices list, printable invoice, emailed to admins; online buttons charge the invoice amount; the next payment marks the oldest open invoice paid)
- ⬜ AutoMapper 12.0.1 has a known advisory (GHSA-rvv3-g6hj-g44x): upgrade needs a licence decision

## Later / optional



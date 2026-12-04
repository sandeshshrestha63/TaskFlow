# TaskFlow

Multi-company task and sprint management (projects, backlog, sprints, Kanban board, burndown, velocity), built with ASP.NET Core 8 MVC, EF Core and SQL Server.

## How it is organised

- **One database, shared tables.** Every company-owned row has a `CompanyId`. `AppDbContext` filters every query by the logged-in user's company and refuses to save rows (or references) belonging to another company. The SuperAdmin sees all companies.
- **Roles:** SuperAdmin (manages companies and users), CompanyAdmin, Employee.
- **Permissions, two levels:** the SuperAdmin chooses what each company can use (Companies → Permissions); the company Admin chooses what each employee can use (Users → Permissions). Codes live in `Constants.Permissions`; each code is also an authorization policy.
- `PLAN.md` tracks what is done and what is next.

## Run locally

Requirements: .NET 8 SDK, SQL Server (Express is fine).

```bash
cd TaskFlow
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=.\\SQLEXPRESS;Database=TaskFlowDB;Trusted_Connection=True;TrustServerCertificate=True;"
# Only needed on an empty database, to create the first SuperAdmin (admin@taskflow.com):
dotnet user-secrets set "SeedAdmin:Password" "<a strong password>"
dotnet run
```

In Development the app applies pending migrations on start.

## Email (optional)

Email is used for "Forgot your password?" on the login page and for email copies of in-app notifications (task assigned, comments, status changes...). Nothing is sent until `Email:Host` is set; set `Email:SendNotifications` to `false` to keep email for password resets only. Any SMTP server works; set the values in configuration and the password as a secret:

| Setting | Gmail | Your hosting provider's server |
|---|---|---|
| `Email:Host` | `smtp.gmail.com` | e.g. `mail.yourdomain.com` |
| `Email:Port` | `587` | usually `587` |
| `Email:EnableSsl` | `true` | `true` |
| `Email:UserName` | your Gmail address | the mailbox login |
| `Email:Password` | a Gmail **App Password** (Google Account → Security → 2-Step Verification → App passwords) | the mailbox password |
| `Email:FromAddress` | your Gmail address | e.g. `noreply@yourdomain.com` |

```bash
dotnet user-secrets set "Email:Host" "smtp.gmail.com"
dotnet user-secrets set "Email:UserName" "you@gmail.com"
dotnet user-secrets set "Email:Password" "<app password>"
dotnet user-secrets set "Email:FromAddress" "you@gmail.com"
```

In production use environment variables (`Email__Host`, `Email__Password`, ...). Port 465 (implicit SSL) isn't supported by .NET's SMTP client; use 587.

## Weekend

Each company Admin picks their non-working days in **Company Settings**; sprint capacity counts only the other days.

## Tests

```bash
dotnet test
```

Tests run against in-memory SQLite (no SQL Server needed). CI runs build and tests on every push and pull request to `main` (`.github/workflows/ci.yml`).

## Deploying

1. Set configuration as environment variables (never in `appsettings.json`):
   - `ConnectionStrings__DefaultConnection`
   - `SeedAdmin__Password` (first deploy only)
   - `ASPNETCORE_ENVIRONMENT=Production`
   - `AllowedHosts=tasks.example.com` (your domain; the app won't start in Production without it)
2. **Apply migrations as a deploy step** (the app does not migrate in Production):
   ```bash
   dotnet ef migrations bundle --project TaskFlow -o efbundle
   ./efbundle --connection "<production connection string>"
   ```
   Back up the database first.
3. Publish and start the app: `dotnet publish TaskFlow -c Release -o out`.
4. Serve it over HTTPS only (cookies are HTTPS-only in Production). Behind a reverse proxy, the login rate limit (20 requests a minute per IP) sees the proxy's IP unless forwarded headers are configured.
5. Attachments are stored on disk under `AttachmentSettings:StorageRoot` (default `TaskFlowFiles`, relative to the app folder). Keep that folder on persistent storage and include it in backups.

## Backups

`tools/backup-db.ps1` backs up the database (`TaskFlowDB_auto_<date>.bak`, in the SQL Server backup folder by default) and deletes its own backups older than 14 days. Manual backups in the same folder are never touched. SQL Server Express has no job scheduler, so schedule the script with Windows Task Scheduler, for example nightly at 2 AM:

```powershell
schtasks /Create /TN "TaskFlow DB backup" /SC DAILY /ST 02:00 /RU SYSTEM `
  /TR "powershell -NoProfile -ExecutionPolicy Bypass -File C:\NobleIdeaSolution\TaskFlow\tools\backup-db.ps1"
```

Options: `-Folder`, `-KeepDays`, `-Server`, `-Database`, or `-ConnectionString` for SQL logins. A backup on the same disk doesn't survive a disk failure, so copy the folder somewhere else as well (another drive or cloud storage).

## Adding a company table

Give it an `int CompanyId` and add `FilterByCompany<YourType>(modelBuilder)` in `AppDbContext`. The test `EveryCompanyTable_HasCompanyFilter` fails if you forget.

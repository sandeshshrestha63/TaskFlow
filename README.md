# TaskFlow

Multi-company task and sprint management (projects, backlog, sprints, Kanban board, burndown, velocity), built with ASP.NET Core 8 MVC, EF Core and SQL Server.

## How it is organised

- **One database, shared tables.** Every company-owned row has a `CompanyId`. `AppDbContext` filters every query by the logged-in user's company and refuses to save rows (or references) belonging to another company. The SuperAdmin sees all companies.
- **Roles:** SuperAdmin (manages companies and users), CompanyAdmin, Employee.
- **Permissions, two levels:** the SuperAdmin chooses what each company can use (Companies → Permissions); the company Admin chooses what each employee can use (Users → Permissions). Codes live in `Constants.Permissions`; each code is also an authorization policy.
- `PLAN.md` tracks what is done and what is next.
- `USER_GUIDE.md` explains how to use each feature (for company admins and employees).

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

## Company addresses (optional)

Each company can have its own web address, e.g. `lumbini.localhost` while developing or `lumbini.tasks.example.com` in production. The SuperAdmin sets it under **Companies → Edit → Web address**. On a company's address the login page says "Sign in to <company>", and only that company's people can sign in there (password, two-factor and Google sign-in alike); an unknown address shows "No company uses this address". The main address keeps working for everyone, including the SuperAdmin.

- **Locally:** nothing to set up. Browsers send `*.localhost` to your own machine, so `http://lumbini.localhost:5258` works once a company has the address `lumbini`.
- **Production:**
  1. Set the base domain: `App__BaseDomain=tasks.example.com`.
  2. Point a wildcard DNS record (`*.tasks.example.com`) at the server, and use a wildcard HTTPS certificate.
  3. Allow both in `AllowedHosts`: `AllowedHosts=tasks.example.com;*.tasks.example.com`.
  4. Google sign-in: add each company's redirect URI (`https://lumbini.tasks.example.com/signin-google`) to the Google OAuth client.

## Two-factor sign-in

Company admins and the SuperAdmin must use it: until they turn it on, TaskFlow only shows them the setup page, and they can't turn it off. Everyone else can turn it on from their menu → **Two-factor sign-in**: scan the QR code with an authenticator app (Google Authenticator, Microsoft Authenticator, 1Password...), confirm a code, and save the 10 recovery codes. After that, login asks for a code after the password (or after Google). Someone who lost their phone and their recovery codes gets back in through an admin: **Users → Reset password** also turns their two-factor sign-in off. Nothing to configure.

## Google sign-in (optional)

The "Continue with Google" button appears only when both settings are set. It signs in **existing** users only (admins still create accounts): the first time, the Google account is linked to the TaskFlow user with the same Google-verified email.

1. In [Google Cloud Console](https://console.cloud.google.com/) → APIs & Services → Credentials, create an **OAuth client ID** of type *Web application*.
2. Add the authorised redirect URI `https://<your-site>/signin-google` (locally: `https://localhost:7159/signin-google`; Google sign-in needs HTTPS, so run the `https` launch profile).
3. Set the values:

```bash
dotnet user-secrets set "Authentication:Google:ClientId" "<client id>"
dotnet user-secrets set "Authentication:Google:ClientSecret" "<client secret>"
```

In production: `Authentication__Google__ClientId` and `Authentication__Google__ClientSecret`.

## Weekend

Each company Admin picks their non-working days in **Company Settings**; sprint capacity counts only the other days.

## Tests

```bash
dotnet test
```

Tests run against in-memory SQLite (no SQL Server needed). CI runs build and tests on every push and pull request to `main` (`.github/workflows/ci.yml`).

## Deploying

The same rules apply wherever it runs:

- **Configuration** goes in environment variables, never in `appsettings.json`.
- **Migrations** run as a deploy step; the app doesn't migrate in Production. Back up the database first.
- **HTTPS only:** cookies are HTTPS-only in Production.
- **Attachments and company logos** live on disk under `AttachmentSettings:StorageRoot`. Keep that folder on persistent storage and include it in backups.

The settings:

| Setting | Example | Notes |
|---|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Production` | |
| `ConnectionStrings__DefaultConnection` | `Server=.\SQLEXPRESS;Database=TaskFlowDB;Trusted_Connection=True;TrustServerCertificate=True;` | |
| `AllowedHosts` | `tasks.example.com;*.tasks.example.com` | Required; the app won't start in Production without it. |
| `App__BaseDomain` | `tasks.example.com` | Company addresses become `<name>.tasks.example.com`. |
| `App__PublicUrl` | `https://tasks.example.com` | Lets notification emails link to the task. |
| `AttachmentSettings__StorageRoot` | `D:\TaskFlowFiles` | Outside the site folder, so publishing never touches it. |
| `SeedAdmin__Password` | a strong password | First start only; creates the SuperAdmin. |
| `Email__...`, `Authentication__Google__...` | see above | Optional. |
| `Billing__DefaultCurrency` | `NPR` | Currency new plans start with (each plan can have its own). |
| `App__BehindProxy` | `true` | Only behind Cloudflare, a load balancer, Azure or Docker. Not for plain IIS. |

### On IIS (Windows Server)

**One-time setup**

1. Install the **.NET 8 Hosting Bundle** on the server, then run `iisreset`.
2. **DNS:** point `tasks.example.com` and `*.tasks.example.com` (an A record each) at the server.
3. **HTTPS certificate** for `tasks.example.com` and `*.tasks.example.com`. A free option is [win-acme](https://www.win-acme.com/):
   - Choose a wildcard certificate with DNS validation; Let's Encrypt only issues wildcards that way.
   - win-acme installs the certificate in IIS and renews it automatically.
4. **Application pool** (IIS Manager → Application Pools → Add): name `TaskFlow`, .NET CLR version **No Managed Code**. Then under Advanced Settings:
   - **Start Mode = AlwaysRunning** and **Idle Time-out = 0**, so the hourly due-date reminders keep running.
   - **Load User Profile = True**, so sign-ins survive app restarts.
5. **Website** (Sites → Add Website):
   - Path `C:\inetpub\taskflow`, pool `TaskFlow`.
   - Binding: https, host `tasks.example.com`, your certificate, **Require SNI**.
   - Add a second https binding with host `*.tasks.example.com`, the same certificate and SNI. IIS 10 accepts wildcard host names.
   - Add an http binding on port 80 for both host names. The app redirects it to https.
6. **Settings:** set the table above in IIS Manager → the site → **Configuration Editor**:
   - Section `system.webServer/aspNetCore`, **From: ApplicationHost.config**, then `environmentVariables`.
   - Keeping them there, not in the site's `web.config`, means publishing can't overwrite them.
7. **Permissions:**
   - Give `IIS AppPool\TaskFlow` **Modify** rights on the storage folder (`D:\TaskFlowFiles`).
   - With a Windows-authentication connection string, also add `IIS AppPool\TaskFlow` as a SQL Server login, with `db_datareader` and `db_datawriter` on the database.
8. **Backups:** schedule `tools/backup-db.ps1` (see Backups below), and back up the storage folder too.
9. **Monitoring:**
   - **Errors and warnings** go to the Windows **Event Viewer** → Windows Logs → **Application** (source ".NET Runtime" or the app's name). Look there first when something fails for a customer.
   - **Uptime:** point a monitor (UptimeRobot, Azure Monitor, a scheduled `curl`) at `https://tasks.example.com/health`. It answers `Healthy` (200) when the app can reach its database, and `Unhealthy` (503) when it can't.

**Each release**

1. Back up the database.
2. Build the migrations and the app on your PC:
   ```bash
   dotnet ef migrations bundle --project TaskFlow -o efbundle.exe
   dotnet publish TaskFlow -c Release -o out
   ```
3. On the server, put an `app_offline.htm` file in `C:\inetpub\taskflow`. This stops the app, so its files aren't locked.
4. Run `efbundle.exe --connection "<connection string>"`.
5. Copy `out\*` into `C:\inetpub\taskflow`.
6. Delete `app_offline.htm`.

**Google sign-in:** add `https://tasks.example.com/signin-google`, and one `https://<company>.tasks.example.com/signin-google` per company address, to the Google OAuth client. Google doesn't accept wildcards there. The public privacy page for Google's sign-in screen is `https://tasks.example.com/Home/Privacy`.

## Backups

`tools/backup-db.ps1` backs up the database (`TaskFlowDB_auto_<date>.bak`, in the SQL Server backup folder by default) and deletes its own backups older than 14 days. Manual backups in the same folder are never touched. SQL Server Express has no job scheduler, so schedule the script with Windows Task Scheduler, for example nightly at 2 AM:

```powershell
schtasks /Create /TN "TaskFlow DB backup" /SC DAILY /ST 02:00 /RU SYSTEM `
  /TR "powershell -NoProfile -ExecutionPolicy Bypass -File C:\NobleIdeaSolution\TaskFlow\tools\backup-db.ps1"
```

Options: `-Folder`, `-KeepDays`, `-Server`, `-Database`, or `-ConnectionString` for SQL logins. A backup on the same disk doesn't survive a disk failure, so copy the folder somewhere else as well (another drive or cloud storage).

## Adding a company table

Give it an `int CompanyId` and add `FilterByCompany<YourType>(modelBuilder)` in `AppDbContext`. The test `EveryCompanyTable_HasCompanyFilter` fails if you forget.

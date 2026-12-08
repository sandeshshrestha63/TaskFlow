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

## Khalti online payments (optional)

When a Khalti key is set, company admins see **Pay with Khalti** on their Billing page for plans priced in NPR. TaskFlow starts the payment, sends them to Khalti, and when they come back it confirms the payment with Khalti's lookup before recording it. Only "Completed" counts. If someone closes the tab before coming back, the payment is checked again when Billing is opened and every hour. Without a key the button stays hidden, and payments are recorded by hand as before.

1. **Test first (sandbox):**
   - Sign up as a merchant at [test-admin.khalti.com](https://test-admin.khalti.com/#/join/merchant) (the login OTP is `987654`) and copy the **live secret key** shown there.
   - Set it:
     ```bash
     dotnet user-secrets set "Khalti:SecretKey" "<sandbox live_secret_key>"
     ```
     `Khalti:BaseUrl` already defaults to the sandbox, `https://dev.khalti.com/api/v2/`.
   - Pay with a test Khalti ID (`9800000000` to `9800000005`), MPIN `1111`, OTP `987654`.
2. **Go live:**
   - Get the live secret key from [admin.khalti.com](https://admin.khalti.com) once Khalti approves your merchant account.
   - Set these on the server:
     - `Khalti__SecretKey=<live key>`
     - `Khalti__BaseUrl=https://khalti.com/api/v2/`
   - Khalti needs at least Rs 10, and takes NPR only.

The Content-Security-Policy allows forms to go to `*.khalti.com` only when a key is set.

## eSewa online payments (optional)

Works like Khalti: when an eSewa key is set, company admins see **Pay with eSewa** on Billing (NPR plans only). TaskFlow sends them to eSewa with a signed form. When they come back, TaskFlow checks the payment with eSewa's status API before recording it. Only `COMPLETE` counts, and an unfinished payment is checked again on Billing and every hour.

1. **Test first:** the defaults already point to eSewa's test environment (product code `EPAYTEST`). Set only the test secret:
   ```bash
   dotnet user-secrets set "Esewa:SecretKey" "8gBm/:&EnhH.1/q"
   ```
   Pay with a test eSewa ID (`9806800001` to `9806800005`), password `Nepal@123`, token `123456`.
2. **Go live:** eSewa gives you a merchant product code and secret key. Set these on the server:
   - `Esewa__SecretKey=<secret>`
   - `Esewa__ProductCode=<your product code>`
   - `Esewa__FormUrl=https://epay.esewa.com.np/api/epay/main/v2/form`
   - `Esewa__StatusUrl=https://epay.esewa.com.np/api/epay/transaction/status/` (confirm this address with eSewa when you sign up).

The Content-Security-Policy allows forms to go to `*.esewa.com.np` only when a key is set.

**Invoices:** when the SuperAdmin sends an invoice, the Khalti and eSewa buttons charge the invoice's amount instead of the plan price. Any payment, online or recorded by hand, marks the oldest open invoice as paid.

## Company sign-up (optional)

Set `App:AllowSignup=true` to let new companies sign themselves up. The sign-in page on the main address then shows **Start a free trial for your company**, at `/Identity/Account/Signup`. A sign-up creates:
- the company, with the usual statuses, priorities and features;
- its first admin, signed in straight away (who sets up two-factor first);
- a 14-day trial.

The trial plan is `Billing:SignupPlan` (a plan name), or else the cheapest offered plan. Without an offered plan, sign-up stays off.

Protections:
- 5 sign-ups an hour per IP;
- a hidden field that catches simple bots;
- it never works on a company's own address.

With `Billing:NotifyEmail` set, you get an email for each sign-up. One thing to know: the form says when an email already has an account, so someone could test whether an email is registered (slowly, given the limit).

## Announcements

SuperAdmin → **Announcements** puts a banner at the top of every page, for all companies or one, for example before maintenance. Times are UTC. Banners show to signed-in company users, and the SuperAdmin sees the all-company ones too. Closing a banner is remembered per browser (localStorage), not per account. No setting needed.

## Help & support page

Everyone has **Help & support** in the sidebar and a **?** button in the top bar. The page shows `USER_GUIDE.md`, which is copied next to the app when it's built or published, so updating the guide and redeploying updates the in-app help. Each person sees only their role's sections (admin and SuperAdmin chapters are hidden from others). The **?** button jumps to the section for the current page (map in `HelpController.AnchorFor`; a test checks that every target exists, so keep guide headings in step).

Optional settings for the support box:
- `App:SupportEmail`: your support address.
- `App:SupportPhone`: a phone number.

Without them, the box lists only the company's own admins.

## Emails to you about companies

Set `Billing:NotifyEmail` (e.g. `Billing__NotifyEmail=you@example.com`) to get a short email when a company:
- pays online with Khalti or eSewa;
- changes its plan;
- downloads all its data.

Each email links to that company's Billing page (needs `App:PublicUrl`). It needs email set up (`Email:Host`). Without the setting, nothing is sent; everything is still on the company's timeline and audit log.

## Plan changes by companies

Company admins can switch plans themselves on Billing (**Change plan**). The new limits apply at once; the new price applies from the next payment, with no part-period charge or refund. Open invoices are cancelled, and automatic invoices (if on) send a new one at the new price. A smaller plan is refused while the company has more people or projects than it allows. Companies with no plan, or with their own limits, can't switch themselves. To stop offering a plan, untick **Offered** on the Plans page.

## Invoices and receipts: your business details and VAT

Invoices and receipts show "TaskFlow" as the seller until you set your own details. All of these are optional:

| Setting | Example |
|---|---|
| `Billing:Seller:Name` | `Noble Idea Solution Pvt. Ltd.` |
| `Billing:Seller:Address` | `Kathmandu, Nepal` |
| `Billing:Seller:Phone`, `Billing:Seller:Email` | `01-4000000` |
| `Billing:Seller:TaxNumber` | your PAN or VAT number |
| `Billing:VatPercent` | `13` |

On a server, write them with double underscores, e.g. `Billing__Seller__Name`.

**Automatic invoices:** set `Billing:AutoInvoiceDays` (e.g. `7`) to have the hourly job invoice each company that many days before its trial or paid period ends. The invoice is for the plan's price and the next period. It's emailed to the company admins when email is set up, and it goes on the billing timeline. TaskFlow sends one per due date, and none while the company already has an open invoice. Empty or `0` turns it off.

With `Billing:VatPercent` set, **plan prices include VAT**. Each invoice and receipt splits its total into "Taxable amount" and "VAT 13%"; what companies pay doesn't change. Leave it empty if you're not VAT-registered. A company's own PAN/VAT number (in Company Settings) is printed under "Bill to" and "Received from".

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
   - **Load User Profile = True**, so  sign-ins survive app restarts.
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

## Personal data requests

For someone who has left, the Users page has **Personal data** (only on deactivated people):
- **Download their data:** the same ZIP as the company export, but only that person's rows and files.
- **Remove personal data:** replaces their name and email with "Former employee N" and removes their phone, password, external logins, two-factor keys, notifications, watches, leave and saved filters. Their work records stay, so reports and history still add up. It's permanent, and the database backups still hold the old data until they age out (14 days by default).

## Company data export

A company admin can download all of the company's data from Company Settings (**Download all data**). It's one ZIP of CSV files plus the attachment files. It's built in a temporary file (deleted after the download), so the server needs free temp space about the size of the company's attachments. It's allowed while the company is read-only, and each download is written in the company's audit log. This is the answer when a company leaves or asks for its data. It is not a backup of the whole site; for that, see Backups.

## Backups

`tools/backup-db.ps1` backs up the database (`TaskFlowDB_auto_<date>.bak`, in the SQL Server backup folder by default) and deletes its own backups older than 14 days. Manual backups in the same folder are never touched. SQL Server Express has no job scheduler, so schedule the script with Windows Task Scheduler, for example nightly at 2 AM:

```powershell
schtasks /Create /TN "TaskFlow DB backup" /SC DAILY /ST 02:00 /RU SYSTEM `
  /TR "powershell -NoProfile -ExecutionPolicy Bypass -File C:\NobleIdeaSolution\TaskFlow\tools\backup-db.ps1"
```

It also zips the files folder (attachments and logos, `AttachmentSettings:StorageRoot`) into the same folder as `TaskFlowFiles_auto_<date>.zip`. By default it looks for `TaskFlow\TaskFlowFiles` next to the `tools` folder; if the app stores files elsewhere, pass `-FilesFolder "D:\TaskFlowFiles"`. If the files folder isn't found, the script warns and still backs up the database.

Options: `-Folder`, `-KeepDays`, `-Server`, `-Database`, `-FilesFolder`, or `-ConnectionString` for SQL logins. A backup on the same disk doesn't survive a disk failure, so copy the folder somewhere else as well (another drive or cloud storage).

**Restore:** stop the site, restore the `.bak` with SQL Server Management Studio (or `RESTORE DATABASE TaskFlowDB FROM DISK='...' WITH REPLACE`), then unzip the `TaskFlowFiles_auto_` zip from the same date into the files folder. Start the site again.

## Adding a company table

Give it an `int CompanyId` and add `FilterByCompany<YourType>(modelBuilder)` in `AppDbContext`. The test `EveryCompanyTable_HasCompanyFilter` fails if you forget.

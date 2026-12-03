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
2. **Apply migrations as a deploy step** (the app does not migrate in Production):
   ```bash
   dotnet ef migrations bundle --project TaskFlow -o efbundle
   ./efbundle --connection "<production connection string>"
   ```
   Back up the database first.
3. Publish and start the app: `dotnet publish TaskFlow -c Release -o out`.
4. Attachments are stored on disk under `AttachmentSettings:StorageRoot` (default `TaskFlowFiles`, relative to the app folder). Keep that folder on persistent storage and include it in backups.

## Adding a company table

Give it an `int CompanyId` and add `FilterByCompany<YourType>(modelBuilder)` in `AppDbContext`. The test `EveryCompanyTable_HasCompanyFilter` fails if you forget.

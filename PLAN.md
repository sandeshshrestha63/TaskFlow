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
8. ✅ **Roles and permissions, two levels** (see section B). SuperAdmin → Companies → Permissions sets what each company can use (its Admins get all of it); company Admin → Users → Permissions sets what each Employee can use, within that. New employees start with the defaults. Stored in `RolePermissions (CompanyId, Role, UserId, Permission)`; claims refresh every minute. Not done yet: hiding Create/Edit buttons inside pages (server still blocks them), logging permission changes, SuperAdmin editing a company's permissions.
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

- ⬜ A permission list (`Projects.View/Create/Edit/Delete`, `Sprints.View/Manage`, `Tasks.View/Create/EditAny/EditOwn/Delete`, `Backlog.Manage`, `Members.Manage`, `Statuses.Manage`, `Priorities.Manage`, `Employees.Manage`, `Reports.View`, `Dashboard.View`)
- ⬜ A `RolePermission` table: (CompanyId, Role, PermissionCode)
- ⬜ A permissions screen: a grid of sections × View/Create/Edit/Delete checkboxes
- ⬜ Default permissions seeded for each new company
- ⬜ Enforced on the server with one permission handler, replacing the hardcoded policies
- ⬜ Menus and buttons hidden when the user lacks the permission
- ⬜ Permission changes take effect without logging users out
- ⬜ Guard rails: an Admin can't grant what they don't have, and can't lock themselves out
- ⬜ Permission changes logged in the activity log
- ⬜ Tests: 403 without the permission; an Admin can't edit another company's permissions
- Later: per-user overrides, custom roles, project-level permissions through `ProjectRole`

## C. Clean up what exists
- 🟡 Real TaskCount, ActiveSprintCount and Progress on project details (hardcoded to 0 in `ProjectService.cs`)
- ⬜ One TempData key for success and error messages
- ⬜ Remove or fill in the empty `CompanyAdminController` and `TaskController`
- ⬜ Open redirect: check `Url.IsLocalUrl` in `EmployeeTaskController` Create and Edit

## D. Finish sprints
- 🟡 Backlog and assigning tasks to sprints
- ⬜ Start sprint, with only one active sprint per project
- ⬜ Complete sprint: unfinished tasks go back to the backlog or into the next sprint
- ⬜ Sprint details tabs: Activity, Files, Reports (build them or remove them)

## E. Azure Boards core
- ⬜ A Kanban/Taskboard with drag-and-drop (the `UpdateTaskStatus` endpoint exists)
- ⬜ Parent/child tasks (`ParentId`)
- ⬜ Story points/effort and remaining work
- ⬜ Capacity planning against `DailyCapacityHours`
- ⬜ Backlog ordering with drag-and-drop
- ⬜ Search and filters

## F. Reports
- ⬜ Sprint burndown
- ⬜ Velocity (once there are finished sprints)
- 🟡 Dashboards with real metrics

## G. Account and notifications
- ✅ In-app notifications
- ⬜ Password reset, email confirmation
- ⬜ Email notifications, @mentions

## H. Production readiness
- ⬜ Global exception middleware, logging
- ⬜ Pagination
- ⬜ Consistent, responsive UI
- ⬜ Migrations at deploy time, not at app startup
- ⬜ Remove the unused SQLite package
- ⬜ A real README, CI and deployment

## Later / optional
- SignalR live updates
- Split `EmployeeTaskController` into an `ITaskService`
- Full work item types (Epic, Feature, Story, Bug, Task)

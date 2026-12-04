using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Constants;
using TaskFlow.Data;
using TaskFlow.Identity;
using TaskFlow.Interfaces;
using TaskFlow.Mapping;
using TaskFlow.Models;
using TaskFlow.SeedData;
using TaskFlow.Services;
using TaskFlow.Services.Notifications;
using TaskFlow.ViewModels.Settings;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllersWithViews();
builder.Services.AddSignalR();
builder.Services.AddHostedService<DueDateReminderService>();
builder.Services.AddRazorPages();

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException(
            "ConnectionStrings:DefaultConnection is not set. Use 'dotnet user-secrets' in development or an environment variable in production.")));

builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
    // Identity defaults also require a digit, upper, lower and a symbol.
    options.Password.RequiredLength = 8;
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
})
.AddEntityFrameworkStores<AppDbContext>()
.AddDefaultTokenProviders();

builder.Services.AddScoped<IUserClaimsPrincipalFactory<ApplicationUser>,ApplicationUserClaimsPrincipalFactory>();

builder.Services.Configure<AttachmentSettings>(builder.Configuration.GetSection(CustomSettings.AttachmentSettings));

//policy improvised version of the roles we can centralize the authorize option and we can apply flexible logics in the policy
builder.Services.AddAuthorization(options =>
{
    // Every page needs a logged-in user unless it is marked [AllowAnonymous].
    options.FallbackPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();

    foreach (var permission in Permissions.All.Keys)
        options.AddPolicy(permission, policy => policy.RequireAssertion(ctx => Permissions.Has(ctx.User, permission)));

    options.AddPolicy(Policies.SuperAdminOnly,
        policy => policy.RequireRole(Roles.SuperAdmin));

    options.AddPolicy(Policies.CompanyAccess,
        policy => policy.RequireRole(Roles.SuperAdmin, Roles.CompanyAdmin));
});
// Re-check each login's security stamp every minute, so deactivated companies are logged out quickly.
builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(1));
builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Identity/Account/Login";
    options.AccessDeniedPath = "/Identity/Account/AccessDenied";
});

#region comment
// ------------------------------------------------------------
// Dependency Injection (DI) Registration
// ------------------------------------------------------------
//
// ASP.NET Core uses Dependency Injection to manage object creation automatically.
//
// Instead of manually creating objects like:
//      var service = new CompanyService();
//
// We register services here so ASP.NET Core can:
// 1. Create the object when needed
// 2. Manage its lifetime (Scoped, Transient, Singleton)
// 3. Inject it automatically into controllers or other services
//
// Example:
//      builder.Services.AddScoped<CompanyService>();
//
// This means:
// - "Whenever CompanyService is required, create and provide one per HTTP request."
//
// ------------------------------------------------------------
// Why this is important:
// ------------------------------------------------------------
// - Keeps code clean and loosely coupled
// - Avoids manual object creation everywhere
// - Makes testing and maintenance easier
// - Central place to manage application dependencies
//
// ------------------------------------------------------------
// Real Flow:
// ------------------------------------------------------------
// Controller → asks for Service
// ASP.NET Core DI Container → provides Service
// Service → uses DbContext → accesses Database
//
// ------------------------------------------------------------
#endregion
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUserServices, CurrentUserServices>();
builder.Services.AddScoped<ITaskActivityService,TaskActivityService>();
builder.Services.AddScoped<ITaskAttachmentService, TaskAttachmentService>();
builder.Services.AddScoped<ICompanyService, CompanyService>();
builder.Services.AddScoped<IDashboardService, DashboardService>();
builder.Services.AddScoped<IDateTimeService, DateTimeService>();
builder.Services.AddScoped<INotificationService, NotificationService>();
builder.Services.AddScoped<IProjectService, ProjectService>();
builder.Services.AddScoped<IProjectMemberService, ProjectMemberService>();
builder.Services.AddScoped<ISprintService, SprintService>();
builder.Services.AddTransient<Microsoft.AspNetCore.Identity.UI.Services.IEmailSender, SmtpEmailSender>();

builder.Services.AddScoped<EmployeeService>();

builder.Services.AddAutoMapper(typeof(MappingProfile));

var app = builder.Build();
//Runs once on the http request and clears out all the instance created to run it
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;

    var context = services.GetRequiredService<AppDbContext>();

    // Development applies migrations on start. Production runs them as a deploy step (see README),
    // so starting the app never changes a live database schema.
    if (app.Environment.IsDevelopment())
        await context.Database.MigrateAsync();

    // Seed Identity (Roles, Admin User, etc.)
    await IdentitySeeder.SeedRolesAndAdminAsync(services);

    // Seed application lookup data
    await InitialSeeder.InitializeAsync(context);
}

//Please dont change the order let it stay as it is, otherwise it will break the code and the application will not run.
// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();


app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Dashboard}/{action=Index}/{id?}");
app.MapRazorPages();
app.MapHub<LiveHub>("/hubs/live");
app.Run();

using Microsoft.AspNetCore.Authentication;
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
// Every POST/PUT/DELETE to an MVC action must carry the antiforgery token (forms add it; jQuery sends it as a header).
builder.Services.AddControllersWithViews(options => options.Filters.Add(new Microsoft.AspNetCore.Mvc.AutoValidateAntiforgeryTokenAttribute()));
builder.Services.AddSignalR();
builder.Services.AddHostedService<DueDateReminderService>();
// Khalti online payments (Services/KhaltiClient.cs); off until Khalti:SecretKey is set.
builder.Services.AddHttpClient<KhaltiClient>(c => c.Timeout = TimeSpan.FromSeconds(20));
// eSewa online payments (Services/EsewaClient.cs); off until Esewa:SecretKey is set.
builder.Services.AddHttpClient<EsewaClient>(c => c.Timeout = TimeSpan.FromSeconds(20));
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
.AddSignInManager<AppSignInManager>()
.AddDefaultTokenProviders();

// "Continue with Google" appears only when both settings exist (user-secrets or environment variables, see README).
var googleClientId = builder.Configuration["Authentication:Google:ClientId"];
var googleClientSecret = builder.Configuration["Authentication:Google:ClientSecret"];
var googleEnabled = !string.IsNullOrWhiteSpace(googleClientId) && !string.IsNullOrWhiteSpace(googleClientSecret);
var khaltiEnabled = !string.IsNullOrWhiteSpace(builder.Configuration["Khalti:SecretKey"]);
var esewaEnabled = !string.IsNullOrWhiteSpace(builder.Configuration["Esewa:SecretKey"]);
if (googleEnabled)
{
    builder.Services.AddAuthentication().AddGoogle(options =>
    {
        options.ClientId = googleClientId!;
        options.ClientSecret = googleClientSecret!;
        // Linking to an existing account requires a Google-verified email (name differs between userinfo versions).
        options.ClaimActions.MapJsonKey("email_verified", "email_verified");
        options.ClaimActions.MapJsonKey("email_verified", "verified_email");
    });
}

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
// Cookies: never readable by script, HTTPS-only outside Development.
var cookieSecurity = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Identity/Account/Login";
    options.AccessDeniedPath = "/Identity/Account/AccessDenied";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = cookieSecurity;
    options.Cookie.SameSite = SameSiteMode.Lax;
});
builder.Services.AddAntiforgery(options =>
{
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = cookieSecurity;
});
// Emailed password-reset links stop working after 2 hours (default is 1 day).
builder.Services.Configure<DataProtectionTokenProviderOptions>(options => options.TokenLifespan = TimeSpan.FromHours(2));
// Don't advertise the server software.
builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

// Per-IP limit on login, forgot-password and reset-password posts: slows password spraying across accounts
// (per-account lockout covers guessing one account) and stops reset-email flooding.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("auth", context => System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
    // Self sign-up (App:AllowSignup): 5 new companies an hour per IP; viewing the page isn't limited.
    options.AddPolicy("signup", context => HttpMethods.IsGet(context.Request.Method)
        ? System.Threading.RateLimiting.RateLimitPartition.GetNoLimiter("get")
        : System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromHours(1) }));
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
builder.Services.AddScoped<TaskService>();

builder.Services.AddAutoMapper(typeof(MappingProfile));

// Password-reset links are built from the request's Host header; with "*" a forged Host would mail victims a link to another site.
if (!builder.Environment.IsDevelopment() && builder.Configuration["AllowedHosts"] is null or "*")
    throw new InvalidOperationException("Set AllowedHosts to the site's domain name(s), e.g. AllowedHosts=tasks.example.com.");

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

// Behind a reverse proxy (Cloudflare, a load balancer, Azure, Docker): take the visitor's IP and https from
// X-Forwarded-*. Off by default: without a proxy anyone could send those headers to dodge the login rate limit.
// IIS in-process hosting doesn't need it.
if (app.Configuration.GetValue<bool>("App:BehindProxy"))
{
    var forwarded = new ForwardedHeadersOptions { ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto };
    forwarded.KnownNetworks.Clear(); // the proxy's address isn't known in advance; only turn this on when a proxy is really in front
    forwarded.KnownProxies.Clear();
    app.UseForwardedHeaders(forwarded);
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

// Security headers on every response. Inline scripts run only with this request's nonce (CspNonceTagHelper);
// styles keep 'unsafe-inline' because many views use style="" attributes (style injection can't run code).
app.Use(async (context, next) =>
{
    var nonce = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
    context.Items[TaskFlow.Helpers.CspNonceTagHelper.ItemKey] = nonce;
    var headers = context.Response.Headers;
    headers["Content-Security-Policy"] =
        "default-src 'self'; " +
        $"script-src 'self' 'nonce-{nonce}'; " +
        "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com https://cdn.jsdelivr.net https://cdnjs.cloudflare.com; " +
        "font-src 'self' data: https://fonts.gstatic.com https://cdn.jsdelivr.net https://cdnjs.cloudflare.com; " +
        "img-src 'self' data:; connect-src 'self'; object-src 'none'; base-uri 'self'; frame-ancestors 'none'; " +
        // The Google button posts here and is redirected to Google; browsers check form-action on that redirect.
        // Likewise "Pay with Khalti" is redirected to Khalti's payment page (test-pay.khalti.com / pay.khalti.com), and
        // "Pay with eSewa" posts a form to eSewa (rc-epay.esewa.com.np / epay.esewa.com.np).
        "form-action 'self'" + (googleEnabled ? " https://accounts.google.com" : "") + (khaltiEnabled ? " https://*.khalti.com" : "") + (esewaEnabled ? " https://*.esewa.com.np" : "");
    headers["X-Content-Type-Options"] = "nosniff";
    headers["X-Frame-Options"] = "DENY";
    headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=(), usb=()";
    headers["Cross-Origin-Opener-Policy"] = "same-origin";
    await next();
});

app.UseStaticFiles();

app.UseRouting();
app.UseRateLimiter();

app.UseAuthentication();

// Company addresses: on <subdomain>.<App:BaseDomain> (e.g. lumbini.localhost) the request belongs to that company.
// AppSignInManager only lets that company's users sign in there; this also turns away anyone signed in there who isn't
// (login cookies are per address, so this is a backstop). The main address works as before for everyone.
var baseDomain = builder.Configuration["App:BaseDomain"] ?? "localhost";
app.Use(async (context, next) =>
{
    var subdomain = Company.SubdomainFromHost(context.Request.Host.Host, baseDomain);
    if (subdomain != null)
    {
        var db = context.RequestServices.GetRequiredService<AppDbContext>();
        var company = await db.Companies.AsNoTracking().FirstOrDefaultAsync(c => c.Subdomain == subdomain && c.IsActive);
        if (company == null)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            await context.Response.WriteAsync("No company uses this address.");
            return;
        }
        context.Items[Company.HostItemKey] = company;

        if (context.User.Identity?.IsAuthenticated == true
            && context.User.FindFirst(CustomClaims.CompanyId)?.Value != company.Id.ToString())
        {
            await context.SignOutAsync(IdentityConstants.ApplicationScheme);
            context.Response.Redirect("/Identity/Account/Login");
            return;
        }
    }
    await next();
});
app.UseAuthorization();

// Admins without two-factor sign-in can only set it up (or log out) until they do; the claim goes once it's on.
app.Use(async (context, next) =>
{
    var path = context.Request.Path;
    if (context.User.HasClaim(c => c.Type == CustomClaims.TwoFactorRequired)
        && !path.StartsWithSegments("/Identity/Account/TwoFactor")
        && !path.StartsWithSegments("/Identity/Account/Logout")
        && !path.StartsWithSegments("/hubs"))
    {
        if (HttpMethods.IsGet(context.Request.Method))
            context.Response.Redirect("/Identity/Account/TwoFactor");
        else
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return;
    }
    await next();
});


app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Dashboard}/{action=Index}/{id?}");
app.MapRazorPages();
app.MapHub<LiveHub>("/hubs/live");
// For uptime monitors: 200 "Healthy" when the app can reach its database, 503 otherwise. No login, no details.
app.MapGet("/health", async (AppDbContext db) => await db.Database.CanConnectAsync() ? Results.Text("Healthy") : Results.Text("Unhealthy", statusCode: 503))
    .AllowAnonymous();
app.Run();

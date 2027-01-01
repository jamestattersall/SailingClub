using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SailingClub.Api;
using SailingClub.Infrastructure;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// Serilog replaces the built-in logging providers; sinks and levels come from the "Serilog" section of appsettings.
// Existing ILogger<T> injections keep working unchanged.
builder.Services.AddSerilog((services, lc) => lc
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext());

builder.Services.AddDbContext<ClubDbContext>(o => o.UseSqlServer(
    builder.Configuration.GetConnectionString("Club"),
    // Retries ride out Azure SQL's brief failovers. Explicit transactions must go through Transactions.RunAsync.
    sql => sql.MigrationsAssembly("SailingClub.Infrastructure")
              .EnableRetryOnFailure(maxRetryCount: 5, maxRetryDelay: TimeSpan.FromSeconds(10), errorNumbersToAdd: null)));

builder.Services.AddIdentity<IdentityUser, IdentityRole>(o =>
{
    o.User.RequireUniqueEmail = true;
    o.Password.RequiredLength = 10;
    o.Lockout.MaxFailedAccessAttempts = 5;
    o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
}).AddEntityFrameworkStores<ClubDbContext>().AddDefaultTokenProviders();

// Cookie auth for an API: answer 401/403 instead of redirecting to a login page.
builder.Services.ConfigureApplicationCookie(o =>
{
    o.Cookie.Name = "club.auth";
    o.Cookie.HttpOnly = true;
    o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.ExpireTimeSpan = TimeSpan.FromHours(8);
    o.SlidingExpiration = true;
    o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; };
});

// Checks a signed-in login against the database every minute (the default is 30), so a changed role, a password reset or a
// deleted login takes effect soon without the person signing out.
builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(1));

// Secure by default: every endpoint needs a signed-in user unless marked [AllowAnonymous].
builder.Services.AddAuthorization(o =>
    o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

// Double-submit pattern: SPA reads the XSRF-TOKEN cookie and echoes it in X-XSRF-TOKEN.
builder.Services.AddAntiforgery(o =>
{
    o.HeaderName = "X-XSRF-TOKEN";
    o.Cookie.Name = "club.csrf";
    o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
});

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.AddPolicy("login", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
    o.AddPolicy("signup", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(10) }));
});

builder.Services.Configure<EmailOptions>(builder.Configuration.GetSection("Email"));
builder.Services.AddScoped<Mailer>();
builder.Services.AddScoped<RenewalService>();
builder.Services.AddScoped<BoatPark>();
builder.Services.AddScoped<DutySwapMail>();
builder.Services.AddScoped<LoginInvites>();
// "Choose your password" links (LoginInvites) carry a password-reset token; give people a few days to use them.
builder.Services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = LoginInvites.LinkLife);
// Online payments are off until GoCardless:AccessToken and GoCardless:WebhookSecret are set (in user-secrets, never appsettings).
builder.Services.Configure<GoCardlessOptions>(builder.Configuration.GetSection("GoCardless"));
builder.Services.AddHttpClient("GoCardless");
builder.Services.AddScoped<GoCardlessService>();
// The wind on the home page is off until Ecowitt:ApplicationKey, Ecowitt:ApiKey and Ecowitt:Mac are set (user-secrets).
builder.Services.Configure<EcowittOptions>(builder.Configuration.GetSection("Ecowitt"));
builder.Services.AddHttpClient("Ecowitt");
builder.Services.AddSingleton<EcowittWind>();
// The 7-day forecast page. Open-Meteo needs no key.
builder.Services.AddHttpClient("OpenMeteo");
builder.Services.AddSingleton<OpenMeteoForecast>();
builder.Services.AddProblemDetails();
builder.Services.AddControllers(o => o.Filters.Add<AntiforgeryFilter>())
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

// One-off command: import members from a membermojo export (Import/MemberImport.cs). It runs instead of the web app, with no
// migrations or seeding: dotnet run --project SailingClub.Api -- import-members "C:\path\file.csv" [--commit]
// Without --commit it is a dry run that only prints the report.
if (args is ["import-members", var csvPath, .. var rest])
    return await SailingClub.Api.Import.MemberImport.RunAsync(app.Services, csvPath, commit: rest.Contains("--commit"));

app.UseExceptionHandler();
// One summary line per request (method, path, status, elapsed time). Placed before static files so page loads are logged too.
app.UseSerilogRequestLogging();
if (!app.Environment.IsDevelopment()) app.UseHsts();
app.UseSecurityHeaders();   // nosniff, no framing, and the page's Content-Security-Policy (SecurityHeaders.cs)
app.UseHttpsRedirection();
app.UseDefaultFiles();
// "no-cache" means the browser keeps its copy but asks the server whether it changed before using it (a cheap 304 when
// it has not), so updated scripts and templates are picked up without a hard refresh.
var staticFiles = new StaticFileOptions
{
    OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl = "no-cache"
};
app.UseStaticFiles(staticFiles);
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapFallbackToFile("index.html", staticFiles).AllowAnonymous();

await Seeder.RunAsync(app.Services, app.Configuration, demoData: app.Environment.IsDevelopment(), webRoot: app.Environment.WebRootPath);
if (app.Configuration["Email:TestRecipient"] is { Length: > 0 } tester && !string.IsNullOrWhiteSpace(tester))
    app.Logger.LogWarning("Email:TestRecipient is set: every email is sent to {Tester} instead of its real recipient. Clear it for live use.", tester.Trim());
app.Run();
return 0;

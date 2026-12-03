using System.Text.Encodings.Web;
using System.Text.Unicode;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.WebEncoders;
using Reparo.Web.Data;
using Reparo.Web.Infrastructure;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(o => o.AddServerHeader = false);
// Keep Spanish letters readable in the HTML (the encoder still escapes <, >, &, quotes).
builder.Services.Configure<WebEncoderOptions>(o => o.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All));

var connectionString = builder.Configuration.GetConnectionString("Reparo")
    ?? throw new InvalidOperationException("Falta la cadena de conexión 'ConnectionStrings:Reparo'.");
builder.Services.AddDbContext<ReparoDbContext>(o => o.UseSqlServer(connectionString));
builder.Services.AddSingleton(TimeProvider.System);
// A fixed application name: each release goes to a new folder in IIS, and without this the key ring would
// change with the folder and every deployment would sign everyone out. On shared hosting the IIS user has no
// profile to keep the keys in, so DataProtection:Store = Database keeps them in SQL Server instead.
var dataProtection = builder.Services.AddDataProtection().SetApplicationName("Reparo");
if (builder.Configuration["DataProtection:Store"] == "Database")
    dataProtection.PersistKeysToDbContext<ReparoDbContext>();

builder.Services
    .AddIdentity<StaffUser, IdentityRole>(o =>
    {
        // Length over character rules (NIST SP 800-63B).
        o.Password.RequiredLength = 12;
        o.Password.RequireDigit = false;
        o.Password.RequireLowercase = false;
        o.Password.RequireUppercase = false;
        o.Password.RequireNonAlphanumeric = false;
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        o.Lockout.AllowedForNewUsers = true;
    })
    .AddEntityFrameworkStores<ReparoDbContext>()
    .AddClaimsPrincipalFactory<StaffClaimsFactory>();
// A deactivated user or a changed role takes effect within a minute, not the default 30.
builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(1));
builder.Services.ConfigureApplicationCookie(o =>
{
    o.LoginPath = "/cuenta/entrar";
    o.LogoutPath = "/cuenta/salir";
    o.AccessDeniedPath = "/cuenta/acceso-denegado";
    o.Cookie.Name = "reparo.sesion";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.ExpireTimeSpan = TimeSpan.FromHours(10);
    o.SlidingExpiration = true;
});

// Everything needs a signed-in user unless marked [AllowAnonymous] (home page, public lookup, sign-in, /health).
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

var lookupLimit = builder.Configuration.GetValue("Lookup:PermitLimit", 10);
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    // Public lookup: per client IP. A per-order lock (TrackingAccess) covers guessing from many IPs.
    o.AddPolicy("lookup", http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = lookupLimit, Window = TimeSpan.FromMinutes(10) }));
});

builder.Services.AddScoped<TrackingGate>();
builder.Services.AddScoped<Reparo.Web.Areas.Taller.Queries.OrderListQuery>();
builder.Services.AddScoped<Reparo.Web.Areas.Taller.Queries.ReportQueries>();
builder.Services.AddScoped<Reparo.Web.Areas.Taller.Queries.CustomerQueries>();
builder.Services.AddScoped<Reparo.Web.Areas.Taller.Queries.WarrantyChainQuery>();
builder.Services.AddHealthChecks().AddDbContextCheck<ReparoDbContext>();
builder.Services.AddControllersWithViews(o =>
{
    o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
    o.Filters.Add<DomainErrorsFilter>();
    o.ModelBinderProviders.Insert(0, new InvariantDecimalBinderProvider());
});
builder.Services.AddRazorPages();

var app = builder.Build();

await AdminBootstrap.RunAsync(app.Services, app.Configuration);
if (app.Configuration.GetValue<bool>("Seed:Demo"))
{
    await DemoSeeder.RunAsync(app.Services, app.Configuration);
    if (app.Configuration.GetValue<bool>("Seed:Exit")) return; // used by deploy/publish.ps1
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/error");
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/error/{0}");
app.UseSecurityHeaders();
app.UseHttpsRedirection();

app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(CostaRicaTime.Culture),
    SupportedCultures = [CostaRicaTime.Culture],
    SupportedUICultures = [CostaRicaTime.Culture],
});

app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets().AllowAnonymous();
app.MapHealthChecks("/health").AllowAnonymous();
app.MapControllers();
app.MapRazorPages();
// Unknown addresses are a 404 for everyone, not a redirect to sign-in (the fallback policy would apply).
app.MapFallback(context =>
{
    context.Response.StatusCode = StatusCodes.Status404NotFound;
    return Task.CompletedTask;
}).AllowAnonymous();

app.Run();

public partial class Program; // visible to WebApplicationFactory in the tests

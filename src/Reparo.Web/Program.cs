using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Reparo.Web.Data;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Reparo")
    ?? throw new InvalidOperationException("Falta la cadena de conexión 'ConnectionStrings:Reparo'.");
builder.Services.AddDbContext<ReparoDbContext>(o => o.UseSqlServer(connectionString));
builder.Services.AddSingleton(TimeProvider.System);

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
        o.User.RequireUniqueEmail = false;
    })
    .AddEntityFrameworkStores<ReparoDbContext>();
// A deactivated user or a changed role takes effect within a minute, not the default 30.
builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(1));

builder.Services.AddHealthChecks().AddDbContextCheck<ReparoDbContext>();
builder.Services.AddControllersWithViews();

var app = builder.Build();

if (app.Configuration.GetValue<bool>("Seed:Demo"))
{
    await DemoSeeder.RunAsync(app.Services, app.Configuration);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();
app.MapHealthChecks("/health").AllowAnonymous();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();

public partial class Program; // visible to WebApplicationFactory in the tests

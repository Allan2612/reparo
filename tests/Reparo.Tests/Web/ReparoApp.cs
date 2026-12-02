using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Reparo.Tests.Infrastructure;
using Reparo.Web.Data;

namespace Reparo.Tests.Web;

/// <summary>The real app on a throwaway SQL Server database, with a few accounts to sign in as.</summary>
public sealed partial class ReparoApp : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string Password = "clave-de-prueba-123";

    public TestDatabase Database { get; } = new();
    public Dictionary<string, string> UserIds { get; } = [];

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Reparo", Database.ConnectionString);
        builder.UseSetting("Lookup:PermitLimit", "10000"); // every test client shares one address
    }

    public async ValueTask InitializeAsync()
    {
        await Database.InitializeAsync();
        await using var scope = Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<StaffUser>>();
        foreach (var (name, role, active) in new[] { ("tecnico1", Roles.Technician, true), ("tecnico2", Roles.Technician, true), ("admin1", Roles.Admin, true), ("sinrol", null, true), ("inactivo", Roles.Technician, false) })
        {
            var user = new StaffUser { UserName = name, FullName = name, IsActive = active };
            Check(await users.CreateAsync(user, Password));
            if (role is not null) Check(await users.AddToRoleAsync(user, role));
            UserIds[name] = user.Id;
        }

        static void Check(IdentityResult r)
        {
            if (!r.Succeeded) throw new InvalidOperationException(string.Join(" ", r.Errors.Select(e => e.Description)));
        }
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await Database.DisposeAsync();
    }

    public HttpClient Browser() => CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    public async Task<HttpClient> SignedInAs(string user)
    {
        var client = Browser();
        var response = await client.PostForm("/cuenta/entrar", "/cuenta/entrar", new() { ["Input.UserName"] = user, ["Input.Password"] = Password });
        if (response.StatusCode != HttpStatusCode.Redirect) throw new InvalidOperationException($"No pudo entrar como {user}.");
        return client;
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    internal static partial Regex TokenPattern();
}

internal static class BrowserExtensions
{
    /// <summary>Loads a page to get its antiforgery token (and cookie), then posts the form fields with it.</summary>
    public static async Task<HttpResponseMessage> PostForm(this HttpClient client, string pageWithForm, string action, Dictionary<string, string> fields)
    {
        var html = await client.GetStringAsync(pageWithForm);
        fields["__RequestVerificationToken"] = ReparoApp.TokenPattern().Match(html).Groups[1].Value;
        return await client.PostAsync(action, new FormUrlEncodedContent(fields));
    }
}

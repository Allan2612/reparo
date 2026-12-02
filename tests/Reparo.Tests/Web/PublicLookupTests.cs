using System.Net;
using Microsoft.EntityFrameworkCore;
using Reparo.Web.Domain;

namespace Reparo.Tests.Web;

public class PublicLookupTests(ReparoApp app) : IClassFixture<ReparoApp>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string NotFound = "No encontramos una orden con ese código y PIN.";

    /// <summary>An order waiting for the customer's answer, with its PIN.</summary>
    private async Task<(int Id, string Code, string Pin)> AwaitingApprovalAsync()
    {
        var tech = new Actor(app.UserIds["tecnico1"], "tecnico1");
        var t = DateTime.UtcNow.AddHours(-5);
        var order = new ServiceOrder(new Customer("Rebeca Solano Mora", "88776655"), new DeviceInfo("Celular", "Samsung", "A54", "SN-SECRETO"),
            "Pantalla quebrada", null, 5000m, tech, t);
        order.ChangeStatus(OrderStatus.Diagnosing, tech, t.AddHours(1));
        order.SetDiagnosis("Pantalla quebrada", t.AddHours(1));
        order.AddQuoteLine(QuoteLineKind.Part, "Pantalla", 1, 60000m, t.AddHours(1));
        order.ChangeStatus(OrderStatus.AwaitingApproval, tech, t.AddHours(2));
        var pin = order.IssueTrackingPin();
        await using var db = app.Database.CreateContext();
        db.ServiceOrders.Add(order);
        await db.SaveChangesAsync(Ct);
        return (order.Id, order.Code, pin);
    }

    private static Task<HttpResponseMessage> Lookup(HttpClient browser, string code, string pin) =>
        browser.PostForm("/", "/consulta", new() { ["Codigo"] = code, ["Pin"] = pin });

    [Fact]
    public async Task Unknown_code_and_wrong_pin_get_the_same_answer()
    {
        var (_, code, _) = await AwaitingApprovalAsync();
        var browser = app.Browser();

        var unknown = await (await Lookup(browser, "R-99999", "ABCDEF")).Content.ReadAsStringAsync(Ct);
        var wrongPin = await (await Lookup(browser, code, "ABCDEF")).Content.ReadAsStringAsync(Ct);

        Assert.Contains(NotFound, unknown);
        Assert.Contains(NotFound, wrongPin);
        Assert.DoesNotContain("Rebeca", wrongPin);
    }

    [Fact]
    public async Task The_right_pin_shows_status_and_quote_but_not_phone_serial_or_full_name()
    {
        var (_, code, pin) = await AwaitingApprovalAsync();

        var html = await (await Lookup(app.Browser(), code.ToLowerInvariant(), pin.ToLowerInvariant())).Content.ReadAsStringAsync(Ct);

        Assert.Contains("Hola, Rebeca.", html);
        Assert.Contains("Esperando aprobación", html);
        Assert.Contains("Aprobar la reparación", html);
        Assert.DoesNotContain("88776655", html);
        Assert.DoesNotContain("SN-SECRETO", html);
        Assert.DoesNotContain("Solano", html);
    }

    [Fact]
    public async Task Five_wrong_pins_lock_the_order_even_for_the_right_pin()
    {
        var (_, code, pin) = await AwaitingApprovalAsync();
        var browser = app.Browser();

        for (var i = 0; i < 5; i++) await Lookup(browser, code, "ZZZZZZ");
        var html = await (await Lookup(browser, code, pin)).Content.ReadAsStringAsync(Ct);

        Assert.Contains("bloqueada", html);
        Assert.DoesNotContain("Hola, Rebeca.", html);
    }

    [Fact]
    public async Task The_customer_approves_on_the_web_and_the_channel_is_recorded()
    {
        var (id, code, pin) = await AwaitingApprovalAsync();
        var browser = app.Browser();
        var page = await (await Lookup(browser, code, pin)).Content.ReadAsStringAsync(Ct);
        var version = System.Text.RegularExpressions.Regex.Match(page, "name=\"rowVersion\" value=\"([^\"]+)\"").Groups[1].Value;

        var response = await browser.PostForm("/", "/consulta/decision",
            new() { ["Codigo"] = code, ["Pin"] = pin, ["approve"] = "true", ["rowVersion"] = version });

        Assert.Contains("la reparación quedó aprobada", await response.Content.ReadAsStringAsync(Ct));
        await using var db = app.Database.CreateContext();
        var order = await db.ServiceOrders.SingleAsync(o => o.Id == id, Ct);
        Assert.Equal((QuoteDecision.Approved, DecisionChannel.Web, (string?)null), (order.QuoteDecision, order.QuoteDecisionChannel, order.QuoteDecidedById));
    }

    [Fact]
    public async Task A_decision_with_a_wrong_pin_is_not_applied()
    {
        var (id, code, _) = await AwaitingApprovalAsync();

        var response = await app.Browser().PostForm("/", "/consulta/decision",
            new() { ["Codigo"] = code, ["Pin"] = "ABCDEF", ["approve"] = "true", ["rowVersion"] = "AAAAAAAAAAA=" });

        Assert.Contains(NotFound, await response.Content.ReadAsStringAsync(Ct));
        await using var db = app.Database.CreateContext();
        Assert.Equal(QuoteDecision.Pending, (await db.ServiceOrders.SingleAsync(o => o.Id == id, Ct)).QuoteDecision);
    }

    [Fact]
    public async Task Lookup_pages_are_not_cached_and_nothing_goes_in_the_url()
    {
        var (_, code, pin) = await AwaitingApprovalAsync();
        var response = await Lookup(app.Browser(), code, pin);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("/consulta", response.RequestMessage!.RequestUri!.AbsolutePath);
    }
}

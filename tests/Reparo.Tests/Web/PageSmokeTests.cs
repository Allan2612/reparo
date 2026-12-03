using System.Net;
using Reparo.Tests.Domain;
using Reparo.Web.Domain;

namespace Reparo.Tests.Web;

/// <summary>
/// Every page opens. Views have logic (next step, progress line, charts) that only fails when rendered, so this
/// loads each page with orders in every status, as admin and as a technician, and expects a 200 without the
/// error page.
/// </summary>
public class PageSmokeTests(ReparoApp app) : IClassFixture<ReparoApp>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly SemaphoreSlim Seeded = new(1, 1);
    private static readonly Dictionary<string, int> OrderIds = [];

    private async Task SeedAsync()
    {
        await Seeded.WaitAsync(Ct);
        try
        {
            if (OrderIds.Count > 0) return;
            var t = ServiceOrderTests.T0;
            var parts = ServiceOrderTests.OrderAt(OrderStatus.InRepair);
            parts.ChangeStatus(OrderStatus.WaitingForParts, ServiceOrderTests.Tech, t.AddDays(1), "Pantalla pedida");
            var cancelled = ServiceOrderTests.OrderAt(OrderStatus.Diagnosing);
            cancelled.ChangeStatus(OrderStatus.Cancelled, ServiceOrderTests.Tech, t.AddDays(1), "El cliente desistió");
            var rejected = ServiceOrderTests.OrderAt(OrderStatus.Ready, approve: false);
            var orders = new Dictionary<string, ServiceOrder>
            {
                ["received"] = ServiceOrderTests.OrderAt(OrderStatus.Received),
                ["diagnosing"] = ServiceOrderTests.OrderAt(OrderStatus.Diagnosing),
                ["awaiting"] = ServiceOrderTests.OrderAt(OrderStatus.AwaitingApproval),
                ["repairing"] = ServiceOrderTests.OrderAt(OrderStatus.InRepair),
                ["parts"] = parts,
                ["ready"] = ServiceOrderTests.OrderAt(OrderStatus.Ready),
                ["rejected"] = rejected,
                ["delivered"] = ServiceOrderTests.OrderAt(OrderStatus.Delivered),
                ["cancelled"] = cancelled,
            };
            await using var db = app.Database.CreateContext();
            db.ServiceOrders.AddRange(orders.Values);
            await db.SaveChangesAsync(Ct);
            foreach (var (name, order) in orders) OrderIds[name] = order.Id;
            OrderIds["customer"] = orders["received"].CustomerId;
        }
        finally { Seeded.Release(); }
    }

    public static TheoryData<string> Pages =>
    [
        "/taller", "/taller/ordenes", "/taller/ordenes?abiertas=true", "/taller/ordenes?mias=true&abiertas=true",
        "/taller/ordenes?q=Ana", "/taller/ordenes/nueva", "/taller/clientes", "/taller/clientes?q=Ana",
        "/taller/reportes", "/taller/reportes/carga", "/taller/reportes/estados", "/taller/reportes/fallas-repetidas",
        "/taller/reportes/rechazos", "/taller/reportes/mejores-clientes", "/taller/reportes/estancadas", "/taller/reportes/saldos",
        "/taller/reportes/actividad", "/taller/reportes/cuellos", "/taller/reportes/tiempos", "/taller/reportes/caja",
        "/taller/reportes/mantenimiento", "/taller/usuarios", "/cuenta/contrasena", "/",
    ];

    [Theory]
    [MemberData(nameof(Pages))]
    public async Task Every_page_opens_for_the_admin(string path)
    {
        await SeedAsync();
        await AssertOpensAsync(await app.SignedInAs("admin1"), path);
    }

    [Theory]
    [InlineData("received")]
    [InlineData("diagnosing")]
    [InlineData("awaiting")]
    [InlineData("repairing")]
    [InlineData("parts")]
    [InlineData("ready")]
    [InlineData("rejected")]
    [InlineData("delivered")]
    [InlineData("cancelled")]
    public async Task An_order_in_every_status_opens_with_its_receipt_for_a_technician(string name)
    {
        await SeedAsync();
        var tech = await app.SignedInAs("tecnico1");
        await AssertOpensAsync(tech, $"/taller/ordenes/{OrderIds[name]}");
        await AssertOpensAsync(tech, $"/taller/ordenes/{OrderIds[name]}/comprobante");
    }

    [Fact]
    public async Task A_customer_page_opens()
    {
        await SeedAsync();
        await AssertOpensAsync(await app.SignedInAs("tecnico1"), $"/taller/clientes/{OrderIds["customer"]}");
    }

    private static async Task AssertOpensAsync(HttpClient browser, string path)
    {
        var response = await browser.GetAsync(path, Ct);
        var html = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{path} → {(int)response.StatusCode}");
        Assert.DoesNotContain("Algo salió mal", html);
    }
}

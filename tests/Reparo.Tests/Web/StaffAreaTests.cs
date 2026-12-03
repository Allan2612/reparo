using System.Net;
using Microsoft.EntityFrameworkCore;
using Reparo.Web.Domain;

namespace Reparo.Tests.Web;

public class StaffAreaTests(ReparoApp app) : IClassFixture<ReparoApp>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<int> CreateOrderAsync(OrderStatus status, string technician = "tecnico1")
    {
        var actor = new Actor(app.UserIds[technician], technician);
        var t = DateTime.UtcNow.AddHours(-3);
        var order = new ServiceOrder(new Customer("Cliente Prueba", "8888" + Random.Shared.Next(1000, 9999)),
            new DeviceInfo("Laptop", "HP", "Pavilion"), "No enciende", null, 5000m, actor, t);
        order.Assign(actor.UserId, t);
        if (status != OrderStatus.Received) order.ChangeStatus(OrderStatus.Diagnosing, actor, t.AddMinutes(1));
        await using var db = app.Database.CreateContext();
        db.ServiceOrders.Add(order);
        await db.SaveChangesAsync(Ct);
        return order.Id;
    }

    [Theory]
    [InlineData("/taller")]
    [InlineData("/taller/ordenes")]
    [InlineData("/taller/usuarios")]
    public async Task Staff_pages_send_anonymous_visitors_to_sign_in(string path)
    {
        var response = await app.Browser().GetAsync(path, Ct);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/cuenta/entrar", response.Headers.Location!.PathAndQuery);
    }

    [Theory]
    [InlineData("/Identity/Account/Register")]
    [InlineData("/Identity/Account/ForgotPassword")]
    [InlineData("/no-existe")]
    public async Task There_is_no_self_registration_and_unknown_pages_are_404(string path)
    {
        var response = await app.Browser().GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Public_pages_and_health_need_no_account()
    {
        var browser = app.Browser();
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/health", Ct)).StatusCode);
    }

    [Fact]
    public async Task A_technician_works_in_the_staff_area_but_cannot_manage_users()
    {
        var tech = await app.SignedInAs("tecnico1");

        Assert.Equal(HttpStatusCode.OK, (await tech.GetAsync("/taller/ordenes", Ct)).StatusCode);
        var users = await tech.GetAsync("/taller/usuarios", Ct);
        Assert.Equal(HttpStatusCode.Redirect, users.StatusCode);
        Assert.StartsWith("/cuenta/acceso-denegado", users.Headers.Location!.PathAndQuery);
    }

    [Fact]
    public async Task An_account_without_a_role_cannot_enter_the_staff_area()
    {
        var nobody = await app.SignedInAs("sinrol");
        var response = await nobody.GetAsync("/taller", Ct);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/cuenta/acceso-denegado", response.Headers.Location!.PathAndQuery);
    }

    [Fact]
    public async Task A_deactivated_account_cannot_sign_in()
    {
        var browser = app.Browser();
        var response = await browser.PostForm("/cuenta/entrar", "/cuenta/entrar",
            new() { ["Input.UserName"] = "inactivo", ["Input.Password"] = ReparoApp.Password });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Usuario o contraseña incorrectos.", await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Posts_without_the_antiforgery_token_are_rejected()
    {
        var id = await CreateOrderAsync(OrderStatus.Received);
        var tech = await app.SignedInAs("tecnico1");

        var response = await tech.PostAsync($"/taller/ordenes/{id}/estado",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["to"] = "Diagnosing" }), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_form_opened_before_someone_else_saved_gets_a_notice_and_changes_nothing()
    {
        var id = await CreateOrderAsync(OrderStatus.Diagnosing);
        var tech = await app.SignedInAs("tecnico1");
        var page = $"/taller/ordenes/{id}";
        var html = await tech.GetStringAsync(page, Ct);
        var staleVersion = System.Text.RegularExpressions.Regex.Match(html, "name=\"rowVersion\" value=\"([^\"]+)\"").Groups[1].Value;

        var first = await tech.PostForm(page, $"{page}/cotizacion", new()
        {
            ["rowVersion"] = staleVersion,
            ["line.Description"] = "Batería",
            ["line.Kind"] = "Part",
            ["line.Quantity"] = "1",
            ["line.UnitPrice"] = "32000.50",
        });
        var second = await tech.PostForm(page, $"{page}/cotizacion", new()
        {
            ["rowVersion"] = staleVersion,
            ["line.Description"] = "Pantalla",
            ["line.Kind"] = "Part",
            ["line.Quantity"] = "1",
            ["line.UnitPrice"] = "60000",
        });

        Assert.Equal(HttpStatusCode.Redirect, first.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, second.StatusCode);
        Assert.Contains("Otra persona cambió esta orden", await tech.GetStringAsync(second.Headers.Location, Ct));

        await using var db = app.Database.CreateContext();
        var lines = await db.QuoteLines.Where(l => l.ServiceOrderId == id).ToListAsync(Ct);
        var line = Assert.Single(lines);
        Assert.Equal(32000.50m, line.UnitPrice); // read with the invariant culture, not es-CR
    }

    [Fact]
    public async Task A_broken_rule_is_shown_as_a_message_not_an_error_page()
    {
        var id = await CreateOrderAsync(OrderStatus.Received);
        var tech = await app.SignedInAs("tecnico1");
        var page = $"/taller/ordenes/{id}";
        var html = await tech.GetStringAsync(page, Ct);
        var version = System.Text.RegularExpressions.Regex.Match(html, "name=\"rowVersion\" value=\"([^\"]+)\"").Groups[1].Value;

        var response = await tech.PostForm(page, $"{page}/estado", new() { ["rowVersion"] = version, ["to"] = "Cancelled" });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("Indique el motivo en la nota.", await tech.GetStringAsync(response.Headers.Location, Ct));
    }

    [Fact]
    public async Task Reception_creates_customer_order_and_pin_and_shows_the_pin_once()
    {
        var reception = await app.SignedInAs("admin1");
        var phone = "6" + Random.Shared.Next(1000000, 9999999);

        var response = await reception.PostForm("/taller/ordenes/nueva", "/taller/ordenes/nueva", new()
        {
            ["Phone"] = phone,
            ["CustomerName"] = "Nueva Clienta",
            ["DeviceType"] = "Celular",
            ["Brand"] = "Xiaomi",
            ["Model"] = "Redmi Note 13",
            ["ReportedFault"] = "Pantalla quebrada",
            ["DiagnosisFee"] = "5000",
        });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var details = await reception.GetStringAsync(response.Headers.Location, Ct);
        Assert.Contains("PIN de consulta", details);
        Assert.DoesNotContain("PIN de consulta", await reception.GetStringAsync(response.Headers.Location, Ct));

        await using var db = app.Database.CreateContext();
        var order = await db.ServiceOrders.Include(o => o.Customer).Include(o => o.Tracking).SingleAsync(o => o.Customer.Phone == phone, Ct);
        Assert.NotNull(order.Tracking);
        Assert.Equal("Nueva Clienta", order.Customer.Name);
    }

    [Fact]
    public async Task Reception_with_a_known_phone_keeps_the_customer_name_and_says_so()
    {
        var reception = await app.SignedInAs("admin1");
        var phone = "7" + Random.Shared.Next(1000000, 9999999);
        await using (var db = app.Database.CreateContext())
        {
            db.Customers.Add(new Customer("Ana Original", phone));
            await db.SaveChangesAsync(Ct);
        }

        var response = await reception.PostForm("/taller/ordenes/nueva", "/taller/ordenes/nueva", new()
        {
            ["Phone"] = phone,
            ["CustomerName"] = "Luis Hijo",
            ["DeviceType"] = "Celular",
            ["Brand"] = "Samsung",
            ["Model"] = "A15",
            ["ReportedFault"] = "No carga",
            ["DiagnosisFee"] = "5000",
        });

        var details = await reception.GetStringAsync(response.Headers.Location, Ct);
        Assert.Contains("ya era de Ana Original", details);
        await using var check = app.Database.CreateContext();
        Assert.Equal("Ana Original", (await check.Customers.SingleAsync(c => c.Phone == phone, Ct)).Name);
    }

    [Fact]
    public async Task Deactivating_a_technician_releases_their_open_orders()
    {
        var id = await CreateOrderAsync(OrderStatus.Diagnosing, technician: "tecnico2");
        var admin = await app.SignedInAs("admin1");

        var response = await admin.PostForm("/taller/usuarios", $"/taller/usuarios/{app.UserIds["tecnico2"]}/desactivar", []);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        await using var db = app.Database.CreateContext();
        Assert.Null((await db.ServiceOrders.SingleAsync(o => o.Id == id, Ct)).AssignedToId);
        Assert.False((await db.Users.SingleAsync(u => u.UserName == "tecnico2", Ct)).IsActive);
    }
}

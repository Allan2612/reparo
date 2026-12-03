using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Time.Testing;
using Reparo.Tests.Domain;
using Reparo.Tests.Infrastructure;
using Reparo.Web.Areas.Taller.Queries;
using Reparo.Web.Data;
using Reparo.Web.Domain;

namespace Reparo.Tests.Reports;

/// <summary>
/// A small, hand-made shop history with known answers for every report. "Now" is fixed (FakeTimeProvider).
/// <code>
/// Ana Mora      O1 Laptop Lenovo IdeaPad 3   received N-2d, deposit 1000 at N-1d, tech      (open)
///               O2 Laptop Lenovo IdeaPad 3   received N-20d, diagnosing N-19d, deposit 500 N-1d, tech  (open, stalled)
///               O3 Laptop Lenovo IdeaPad 3   N-60d → approved 20000 → ready N-52d → delivered N-50d (10 days)
///               O6 warranty return of O3     received N-30d     (open, stalled)
/// Luis Castro   O4 Celular Samsung A54       N-100d → approved 30000 → delivered N-95d (5 days)
///               O5 Celular Samsung A54       N-40d → rejected → ready N-38d, owes 5000 diagnosis (open, stalled)
/// Sofía Rojas   O7 Celular Motorola G84      N-150d → approved 10000 → delivered N-140d (10 days)
///               O8, O9 Celular Motorola G84  N-150d → rejected → paid 5000 → delivered
/// </code>
/// </summary>
public sealed class ReportsFixture : IAsyncLifetime
{
    public static readonly DateTime N = new(2026, 6, 15, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Actor Tech = ServiceOrderTests.Tech;
    private static readonly Actor Reception = ServiceOrderTests.Reception;

    public TestDatabase Database { get; } = new();
    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(N));
    public Dictionary<string, ServiceOrder> Orders { get; } = [];
    public Dictionary<string, Customer> Customers { get; } = [];

    public ReportQueries Reports(ReparoDbContext db) => new(db, Clock);
    public static CustomerQueries CustomerQueriesFor(ReparoDbContext db) => new(db);
    public static WarrantyChainQuery WarrantyChainFor(ReparoDbContext db) => new(db);

    public async ValueTask InitializeAsync()
    {
        await Database.InitializeAsync();
        await using var db = Database.CreateContext();

        var role = new IdentityRole(Roles.Technician) { NormalizedName = Roles.Technician.ToUpperInvariant() };
        db.Roles.Add(role);
        db.Users.Add(new StaffUser { Id = "u-idle", UserName = "u-idle", FullName = "Ocioso" });
        db.UserRoles.Add(new IdentityUserRole<string> { UserId = Tech.UserId, RoleId = role.Id });
        db.UserRoles.Add(new IdentityUserRole<string> { UserId = "u-idle", RoleId = role.Id });

        var ana = Customers["ana"] = new Customer("Ana Mora", "88880001");
        var luis = Customers["luis"] = new Customer("Luis Castro", "88880002");
        var sofia = Customers["sofia"] = new Customer("Sofía Rojas", "88880003");

        var o1 = New("O1", ana, ("Laptop", "Lenovo", "IdeaPad 3", "MORA-1"), N.AddDays(-2));
        o1.Assign(Tech.UserId, N.AddDays(-2));
        o1.AddPayment(PaymentKind.Deposit, PaymentMethod.Cash, 1000m, Tech, N.AddDays(-1));

        var o2 = New("O2", ana, ("Laptop", "Lenovo", "IdeaPad 3", null), N.AddDays(-20));
        o2.Assign(Tech.UserId, N.AddDays(-20));
        o2.ChangeStatus(OrderStatus.Diagnosing, Tech, N.AddDays(-19));
        o2.AddPayment(PaymentKind.Deposit, PaymentMethod.Sinpe, 500m, Tech, N.AddDays(-1));

        var o3 = New("O3", ana, ("Laptop", "Lenovo", "IdeaPad 3", "LN-3"), N.AddDays(-60));
        Quote(o3, 20000m, N.AddDays(-59), approve: true);
        Repair(o3, N.AddDays(-55), ready: N.AddDays(-52));
        Deliver(o3, N.AddDays(-50));

        var o4 = New("O4", luis, ("Celular", "Samsung", "A54", "SN-A54-1"), N.AddDays(-100));
        Quote(o4, 30000m, N.AddDays(-99), approve: true);
        Repair(o4, N.AddDays(-98), ready: N.AddDays(-96));
        Deliver(o4, N.AddDays(-95));

        var o5 = New("O5", luis, ("Celular", "Samsung", "A54", null), N.AddDays(-40));
        Quote(o5, 25000m, N.AddDays(-39), approve: false);
        o5.ChangeStatus(OrderStatus.Ready, Tech, N.AddDays(-38));

        var o7 = New("O7", sofia, ("Celular", "Motorola", "G84", null), N.AddDays(-150));
        Quote(o7, 10000m, N.AddDays(-149), approve: true);
        Repair(o7, N.AddDays(-148), ready: N.AddDays(-141));
        Deliver(o7, N.AddDays(-140));
        o7.IssueTrackingPin(); // closed long ago: its PIN is no longer needed
        foreach (var name in new[] { "O8", "O9" })
        {
            var o = New(name, sofia, ("Celular", "Motorola", "G84", null), N.AddDays(-150));
            Quote(o, 15000m, N.AddDays(-149), approve: false);
            o.ChangeStatus(OrderStatus.Ready, Tech, N.AddDays(-148));
            Deliver(o, N.AddDays(-147));
        }

        db.ServiceOrders.AddRange(Orders.Values);
        await db.SaveChangesAsync();

        // Under warranty: needs O3's id, so after the first save.
        var o6 = new ServiceOrder(ana, new DeviceInfo("Laptop", "Lenovo", "IdeaPad 3", "LN-3"), "Falla otra vez", null, 5000m, Reception, N.AddDays(-30), warrantyOf: o3);
        Orders["O6"] = o6;
        db.ServiceOrders.Add(o6);
        await db.SaveChangesAsync();
    }

    public async ValueTask DisposeAsync() => await Database.DisposeAsync();

    private ServiceOrder New(string name, Customer customer, (string Type, string Brand, string Model, string? Serial) device, DateTime at) =>
        Orders[name] = new ServiceOrder(customer, new DeviceInfo(device.Type, device.Brand, device.Model, device.Serial), "Falla", null, 5000m, Reception, at);

    private static void Quote(ServiceOrder o, decimal price, DateTime at, bool approve)
    {
        o.ChangeStatus(OrderStatus.Diagnosing, Tech, at);
        o.SetDiagnosis("Diagnóstico", at);
        o.AddQuoteLine(QuoteLineKind.Part, "Pieza", 1, price, at);
        o.ChangeStatus(OrderStatus.AwaitingApproval, Tech, at.AddHours(2));
        o.DecideQuote(approve, DecisionChannel.Web, null, at.AddHours(5));
    }

    private static void Repair(ServiceOrder o, DateTime start, DateTime ready)
    {
        o.ChangeStatus(OrderStatus.InRepair, Tech, start);
        o.ChangeStatus(OrderStatus.Ready, Tech, ready);
    }

    private static void Deliver(ServiceOrder o, DateTime at)
    {
        o.AddPayment(o.QuoteDecision == QuoteDecision.Approved ? PaymentKind.Final : PaymentKind.DiagnosisFee, PaymentMethod.Cash, o.Balance, Tech, at);
        o.ChangeStatus(OrderStatus.Delivered, Tech, at);
    }
}

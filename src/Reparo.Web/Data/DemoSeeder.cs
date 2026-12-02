using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Reparo.Web.Domain;

namespace Reparo.Web.Data;

/// <summary>
/// Fills an empty database with made-up data for the demo and the screenshots: staff, about 200 orders over
/// six months in every status, warranty returns, rejected quotes and payments. Every order is driven through
/// the domain, so history, totals and balances are consistent. The random seed is fixed: same data every run.
/// Runs only when Seed:Demo=true, and only on a database without orders.
/// </summary>
public static class DemoSeeder
{
    private const int OrderCount = 200;
    private const int RecentCount = 30;
    private static readonly TimeSpan Span = TimeSpan.FromDays(182);
    private static readonly TimeSpan Recent = TimeSpan.FromDays(7);

    public static async Task RunAsync(IServiceProvider services, IConfiguration config)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ReparoDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<StaffUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var log = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(DemoSeeder));
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;

        if (await db.ServiceOrders.AnyAsync())
        {
            log.LogInformation("Datos de ejemplo: la base ya tiene órdenes, no se agrega nada.");
            return;
        }
        var password = config["Seed:DemoPassword"];
        if (password is not { Length: >= 12 })
            throw new InvalidOperationException("Seed:DemoPassword debe tener al menos 12 caracteres.");

        foreach (var role in new[] { Roles.Admin, Roles.Technician })
            if (!await roles.RoleExistsAsync(role)) await roles.CreateAsync(new IdentityRole(role));

        var admin = await CreateUser(users, "admin", "Laura Méndez", Roles.Admin, password, active: true);
        var techs = new[]
        {
            await CreateUser(users, "diego", "Diego Arias", Roles.Technician, password, active: true),
            await CreateUser(users, "maria", "María Fernández", Roles.Technician, password, active: true),
            await CreateUser(users, "jose", "José Quesada", Roles.Technician, password, active: true),
        };
        // A technician who left: owns old history, no open orders (shows up with 0 in the workload report).
        var former = await CreateUser(users, "carlos", "Carlos Rojas", Roles.Technician, password, active: false);

        var rng = new Random(20261202);
        var customers = Enumerable.Range(0, 130).Select(_ => NewCustomer(rng)).ToList();
        var start = now - Span;
        var orders = new List<ServiceOrder>();

        for (var i = 0; i < OrderCount; i++)
        {
            // The last RecentCount orders fall in the last week, so the demo has work in every open status.
            var created = i < OrderCount - RecentCount
                ? start + (Span - Recent) * (i / (double)(OrderCount - RecentCount))
                : now - Recent + Recent * ((i - (OrderCount - RecentCount)) / (double)RecentCount);
            created += TimeSpan.FromMinutes(rng.Next(0, 300));
            if (created >= now) created = now - TimeSpan.FromMinutes(30);
            var customer = rng.NextDouble() < 0.3 && orders.Count > 0 ? orders[rng.Next(orders.Count)].Customer : customers[rng.Next(customers.Count)];
            var tech = created < now - TimeSpan.FromDays(120) && rng.NextDouble() < 0.3 ? former : techs[rng.Next(techs.Length)];
            orders.Add(Walk(rng, NewOrder(rng, customer, created, admin, null), tech, admin, now));
        }
        db.ServiceOrders.AddRange(orders);
        await db.SaveChangesAsync();

        // Warranty returns, under orders saved above (they need the parent's id).
        var returns = new List<ServiceOrder>();
        foreach (var parent in orders.Where(o => o.WarrantyDays > 0 && rng.NextDouble() < 0.08))
        {
            var at = parent.DeliveredAtUtc!.Value + TimeSpan.FromDays(rng.Next(5, 80));
            if (at >= now || !parent.IsUnderWarranty(at)) continue;
            var order = NewOrder(rng, parent.Customer, at, admin, parent);
            returns.Add(Walk(rng, order, techs[rng.Next(techs.Length)], admin, now));
        }
        db.ServiceOrders.AddRange(returns);
        await db.SaveChangesAsync();

        // PINs only for a few open orders (hashing is slow on purpose); written to the log so the demo can use
        // them. Made-up data only: real PINs are never logged.
        foreach (var order in orders.Concat(returns).Where(o => !o.IsClosed).OrderByDescending(o => o.CreatedAtUtc).Take(5))
            log.LogInformation("Datos de ejemplo: consulta pública {Code} con PIN {Pin}", order.Code, order.IssueTrackingPin());
        await db.SaveChangesAsync();
        log.LogInformation("Datos de ejemplo: {Orders} órdenes, {Returns} reingresos por garantía.", orders.Count, returns.Count);
    }

    private static ServiceOrder NewOrder(Random rng, Customer customer, DateTime at, Actor reception, ServiceOrder? warrantyOf)
    {
        var (type, brand, model) = Devices[rng.Next(Devices.Length)];
        var serial = rng.NextDouble() < 0.85 ? $"{brand[..2].ToUpperInvariant()}{rng.Next(100000, 999999)}" : null;
        if (warrantyOf is not null) (type, brand, model, serial) = (warrantyOf.DeviceType, warrantyOf.Brand, warrantyOf.Model, warrantyOf.SerialNumber);
        var fault = warrantyOf is null ? Faults[rng.Next(Faults.Length)].Fault : "Volvió a fallar después de la reparación";
        var accessories = rng.NextDouble() < 0.5 ? "Cargador" : null;
        return new ServiceOrder(customer, new DeviceInfo(type, brand, model, serial), fault, accessories,
            diagnosisFee: rng.NextDouble() < 0.8 ? 5000m : 0m, reception, at, warrantyOf);
    }

    /// <summary>Moves an order along a plausible path until it ends or its next step would be in the future.</summary>
    private static ServiceOrder Walk(Random rng, ServiceOrder o, Actor tech, Actor admin, DateTime now)
    {
        var t = o.CreatedAtUtc;
        bool Next(double minHours, double maxHours)
        {
            t += TimeSpan.FromHours(minHours + rng.NextDouble() * (maxHours - minHours));
            return t < now;
        }

        if (!Next(0.2, 2)) return o;
        o.Assign(tech.UserId, t);
        if (!Next(2, 30)) return o;
        if (rng.NextDouble() < 0.04)
        {
            o.ChangeStatus(OrderStatus.Cancelled, admin, t, "El cliente retiró el equipo sin revisar");
            return o;
        }
        o.ChangeStatus(OrderStatus.Diagnosing, tech, t);
        if (!Next(1, 24)) return o;

        var (_, diagnosis, parts) = Faults.FirstOrDefault(f => f.Fault == o.ReportedFault, Faults[rng.Next(Faults.Length)]);
        o.SetDiagnosis(diagnosis, t);
        var underWarranty = o.ParentOrderId is not null;
        foreach (var (description, price) in parts) o.AddQuoteLine(QuoteLineKind.Part, description, 1, underWarranty ? 0m : price, t);
        o.AddQuoteLine(QuoteLineKind.Labor, underWarranty ? "Mano de obra (garantía)" : "Mano de obra", 1, underWarranty ? 0m : 12000m, t);
        o.ChangeStatus(OrderStatus.AwaitingApproval, tech, t);
        if (!Next(1, 48)) return o;

        var approve = o.ParentOrderId is not null || rng.NextDouble() < 0.75;
        var web = rng.NextDouble() < 0.5;
        o.DecideQuote(approve, web ? DecisionChannel.Web : DecisionChannel.Phone, web ? null : admin.UserId, t);
        if (approve && o.Total > 0 && rng.NextDouble() < 0.3)
            o.AddPayment(PaymentKind.Deposit, RandomMethod(rng), decimal.Round(o.Total / 2, 0), admin, t);

        if (approve)
        {
            if (!Next(1, 24)) return o;
            o.ChangeStatus(OrderStatus.InRepair, tech, t);
            if (rng.NextDouble() < 0.2)
            {
                if (!Next(1, 8)) return o;
                o.ChangeStatus(OrderStatus.WaitingForParts, tech, t, "Pedido de repuesto al proveedor");
                if (!Next(48, 240)) return o;
                o.ChangeStatus(OrderStatus.InRepair, tech, t);
            }
            if (!Next(4, 72)) return o;
        }
        else if (!Next(1, 24)) return o;
        o.ChangeStatus(OrderStatus.Ready, tech, t);

        if (rng.NextDouble() < 0.9)
        {
            if (!Next(2, 24 * 7)) return o;
            if (o.Balance > 0)
                o.AddPayment(o.QuoteDecision == QuoteDecision.Approved ? PaymentKind.Final : PaymentKind.DiagnosisFee, RandomMethod(rng), o.Balance, admin, t);
            o.ChangeStatus(OrderStatus.Delivered, admin, t);
        }
        else if (now - t > ServiceOrder.AbandonAfter + TimeSpan.FromDays(1))
        {
            o.ChangeStatus(OrderStatus.Abandoned, admin, t + ServiceOrder.AbandonAfter + TimeSpan.FromHours(1), "Sin retirar después de 90 días");
        }
        return o;
    }

    private static PaymentMethod RandomMethod(Random rng) => rng.NextDouble() switch
    {
        < 0.45 => PaymentMethod.Sinpe,
        < 0.75 => PaymentMethod.Cash,
        _ => PaymentMethod.Card,
    };

    private static Customer NewCustomer(Random rng)
    {
        var name = $"{FirstNames[rng.Next(FirstNames.Length)]} {LastNames[rng.Next(LastNames.Length)]} {LastNames[rng.Next(LastNames.Length)]}";
        var phone = $"{"678"[rng.Next(3)]}{rng.Next(1000000, 9999999)}";
        return new Customer(name, phone);
    }

    private static async Task<Actor> CreateUser(UserManager<StaffUser> users, string userName, string fullName, string role, string password, bool active)
    {
        var user = new StaffUser { UserName = userName, FullName = fullName, IsActive = active };
        var result = await users.CreateAsync(user, password);
        if (!result.Succeeded) throw new InvalidOperationException(string.Join(" ", result.Errors.Select(e => e.Description)));
        await users.AddToRoleAsync(user, role);
        return new Actor(user.Id, fullName);
    }

    private static readonly string[] FirstNames =
        ["Ana", "Luis", "Sofía", "Andrés", "Valeria", "Carlos", "Daniela", "Jorge", "Camila", "Esteban", "Gabriela", "Pablo", "Mariana", "Kevin", "Natalia", "Fabián", "Paola", "Ricardo", "Adriana", "Mauricio"];

    private static readonly string[] LastNames =
        ["Mora", "Vargas", "Jiménez", "Rojas", "Solís", "Castro", "Chaves", "Alvarado", "Quirós", "Calderón", "Araya", "Zúñiga", "Monge", "Navarro", "Villalobos", "Brenes", "Ureña", "Salazar"];

    private static readonly (string Type, string Brand, string Model)[] Devices =
    [
        ("Laptop", "Lenovo", "IdeaPad 3"), ("Laptop", "HP", "Pavilion 15"), ("Laptop", "Dell", "Inspiron 15"),
        ("Laptop", "Acer", "Aspire 5"), ("Laptop", "Asus", "VivoBook 15"), ("Celular", "Samsung", "Galaxy A54"),
        ("Celular", "Samsung", "Galaxy A15"), ("Celular", "Xiaomi", "Redmi Note 13"), ("Celular", "Motorola", "Moto G84"),
        ("Celular", "Apple", "iPhone 12"), ("Tableta", "Samsung", "Galaxy Tab A9"), ("Consola", "Sony", "PlayStation 5"),
        ("Cámara IP", "Hikvision", "DS-2CD1043"), ("Impresora", "Epson", "L3250"),
    ];

    private static readonly (string Fault, string Diagnosis, (string Part, decimal Price)[] Parts)[] Faults =
    [
        ("No enciende", "Puerto de carga dañado", [("Puerto de carga", 15000m)]),
        ("Pantalla quebrada", "Pantalla quebrada, el táctil no responde", [("Pantalla completa", 68000m)]),
        ("La batería dura muy poco", "Batería con 62 % de capacidad", [("Batería", 32000m)]),
        ("Se calienta y se apaga", "Ventilador obstruido y pasta térmica seca", [("Pasta térmica", 4000m), ("Ventilador", 18000m)]),
        ("Muy lenta", "Disco mecánico con sectores dañados", [("SSD 512 GB", 38000m)]),
        ("No carga", "Cargador dañado", [("Cargador original", 24000m)]),
        ("Se mojó", "Daño por líquido en la placa", [("Limpieza ultrasónica", 15000m), ("Conector de batería", 9000m)]),
        ("No da imagen", "Falla en el cable de video", [("Cable flex de pantalla", 21000m)]),
        ("Teclado no funciona", "Teclado con teclas muertas", [("Teclado", 27000m)]),
        ("No conecta a wifi", "Antena desconectada", [("Antena wifi", 8000m)]),
    ];
}

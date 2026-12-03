using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Reparo.Web.Data;
using Reparo.Web.Domain;
using Reparo.Web.Infrastructure;

namespace Reparo.Web.Areas.Taller.Queries;

/// <summary>A report ready to show: what it answers, how (the SQL technique), the rows and the SQL that ran.</summary>
public sealed record ReportResult(string Title, string Question, string Technique, string[] Columns, bool[] Numeric, IReadOnlyList<ReportRow> Rows, string Sql);

public sealed record ReportRow(string? Href, string[] Cells);

/// <summary>
/// The reports. Day-to-day questions use LINQ (EF Core writes the SQL); window functions, CTEs and UNION use
/// SQL written here, always as interpolated strings that EF Core turns into parameters, never concatenated.
/// Each report keeps the SQL it ran so the page can show it ("Ver SQL").
/// </summary>
public sealed partial class ReportQueries(ReparoDbContext db, TimeProvider clock)
{
    public static readonly IReadOnlyList<(string Slug, string Title, string Technique, string Question)> All =
    [
        ("carga", "Carga por técnico", "LEFT JOIN", "Órdenes abiertas de cada técnico, incluidos los que no tienen ninguna."),
        ("estados", "Órdenes por estado", "RIGHT JOIN", "Cuántas órdenes hay en cada estado, aunque alguno esté vacío."),
        ("fallas-repetidas", "Fallas repetidas", "GROUP BY + HAVING", "Marcas y modelos que llegaron 3 veces o más en 90 días."),
        ("rechazos", "Rechazo de cotizaciones", "GROUP BY + HAVING", "En qué tipo de equipo se rechazan más las cotizaciones."),
        ("mejores-clientes", "Mejores clientes", "Subconsulta en WHERE", "Clientes que han pagado más que el cliente promedio."),
        ("estancadas", "Órdenes estancadas", "NOT EXISTS", "Órdenes abiertas que no se han movido en 7 días."),
        ("saldos", "Saldos pendientes", "Vista SQL", "Equipos listos para retirar con dinero por cobrar."),
        ("actividad", "Último movimiento", "ROW_NUMBER()", "Lo último que pasó con cada orden abierta, y quién lo hizo."),
        ("cuellos", "Cuellos de botella", "LAG() + CTE", "Cuánto tiempo pasan las órdenes en cada estado."),
        ("tiempos", "Tiempos de reparación", "PERCENTILE_CONT", "Mediana de días de la recepción a la entrega, por tipo de equipo."),
        ("caja", "Caja de 30 días", "CTE + GENERATE_SERIES + SUM() OVER", "Ingresos por día con acumulado, incluidos los días sin pagos."),
    ];

    private static readonly OrderStatus[] Closed = [OrderStatus.Delivered, OrderStatus.Cancelled, OrderStatus.Abandoned];
    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    private static string N(decimal d) => d.ToString("N2", CostaRicaTime.Culture);
    private static string N(double d) => d.ToString("N1", CostaRicaTime.Culture);
    private static string I(int i) => i.ToString(CostaRicaTime.Culture);

    public Task<ReportResult> RunAsync(string slug, CancellationToken ct) => slug switch
    {
        "carga" => WorkloadAsync(ct),
        "estados" => StatusCountsAsync(ct),
        "fallas-repetidas" => RepeatFaultsAsync(ct),
        "rechazos" => RejectionsAsync(ct),
        "mejores-clientes" => TopCustomersAsync(ct),
        "estancadas" => StalledAsync(ct),
        "saldos" => BalancesAsync(ct),
        "actividad" => LatestActivityAsync(ct),
        "cuellos" => BottlenecksAsync(ct),
        "tiempos" => RepairTimesAsync(ct),
        "caja" => CashAsync(ct),
        _ => throw new KeyNotFoundException(slug),
    };

    /// <summary>LEFT JOIN (.NET 10 <c>LeftJoin</c>): every technician, also those with no open orders (0).</summary>
    public async Task<ReportResult> WorkloadAsync(CancellationToken ct)
    {
        var technicians = from u in db.Users
                          join ur in db.UserRoles on u.Id equals ur.UserId
                          join r in db.Roles on ur.RoleId equals r.Id
                          where r.Name == Roles.Technician
                          select u;
        var query = technicians
            .LeftJoin(db.ServiceOrders.Where(o => !Closed.Contains(o.Status)), u => u.Id, o => o.AssignedToId,
                (u, o) => new { u.FullName, u.IsActive, OrderId = o == null ? (int?)null : o.Id, Status = o == null ? (OrderStatus?)null : o.Status })
            .GroupBy(x => new { x.FullName, x.IsActive })
            .Select(g => new
            {
                g.Key.FullName,
                g.Key.IsActive,
                Open = g.Count(x => x.OrderId != null),
                Waiting = g.Count(x => x.Status == OrderStatus.WaitingForParts),
            })
            .OrderByDescending(x => x.Open).ThenBy(x => x.FullName);

        var rows = await query.ToListAsync(ct);
        return new("Carga por técnico", "¿Cuántas órdenes abiertas tiene cada técnico, incluidos los que no tienen ninguna?", "LEFT JOIN",
            ["Técnico", "Estado", "Abiertas", "Esperando repuestos"], [false, false, true, true],
            [.. rows.Select(r => new ReportRow(null, [r.FullName, r.IsActive ? "Activo" : "Desactivado", I(r.Open), I(r.Waiting)]))],
            query.ToQueryString());
    }

    /// <summary>RIGHT JOIN (.NET 10 <c>RightJoin</c>) against the status table: every status, also the empty ones.</summary>
    public async Task<ReportResult> StatusCountsAsync(CancellationToken ct)
    {
        var query = db.ServiceOrders
            .RightJoin(db.OrderStatuses, o => o.Status, s => s.Code, (o, s) => new { Status = s, OrderId = o == null ? (int?)null : o.Id })
            .GroupBy(x => new { x.Status.Code, x.Status.Name, x.Status.SortOrder })
            .OrderBy(g => g.Key.SortOrder)
            .Select(g => new { g.Key.Code, g.Key.Name, Count = g.Count(x => x.OrderId != null) });

        var rows = await query.ToListAsync(ct);
        return new("Órdenes por estado", "¿Cuántas órdenes hay en cada estado, aunque alguno esté vacío?", "RIGHT JOIN",
            ["Estado", "Órdenes"], [false, true],
            [.. rows.Select(r => new ReportRow($"/taller/ordenes?estado={r.Code}", [r.Name, I(r.Count)]))],
            query.ToQueryString());
    }

    /// <summary>GROUP BY + HAVING: brand and model with three or more orders in 90 days.</summary>
    public async Task<ReportResult> RepeatFaultsAsync(CancellationToken ct)
    {
        var since = Now.AddDays(-90);
        var query = db.ServiceOrders
            .Where(o => o.CreatedAtUtc >= since)
            .GroupBy(o => new { o.Brand, o.Model })
            .Where(g => g.Count() >= 3)
            .Select(g => new { g.Key.Brand, g.Key.Model, Orders = g.Count(), Returns = g.Count(o => o.ParentOrderId != null), Last = g.Max(o => o.CreatedAtUtc) })
            .OrderByDescending(x => x.Orders).ThenBy(x => x.Brand);

        var rows = await query.ToListAsync(ct);
        return new("Fallas repetidas", "¿Qué marcas y modelos llegaron 3 veces o más en los últimos 90 días?", "GROUP BY + HAVING",
            ["Marca", "Modelo", "Órdenes", "Reingresos por garantía", "Última"], [false, false, true, true, false],
            [.. rows.Select(r => new ReportRow($"/taller/ordenes?q={Uri.EscapeDataString(r.Model)}", [r.Brand, r.Model, I(r.Orders), I(r.Returns), r.Last.Day()]))],
            query.ToQueryString());
    }

    /// <summary>GROUP BY + HAVING with a conditional count: rejected quotes per device type (at least 5 answers).</summary>
    public async Task<ReportResult> RejectionsAsync(CancellationToken ct)
    {
        var query = db.ServiceOrders
            .Where(o => o.QuoteDecision != QuoteDecision.Pending)
            .GroupBy(o => o.DeviceType)
            .Where(g => g.Count() >= 5)
            .Select(g => new { Type = g.Key, Answered = g.Count(), Rejected = g.Count(o => o.QuoteDecision == QuoteDecision.Rejected) })
            .OrderByDescending(x => (double)x.Rejected / x.Answered);

        var rows = await query.ToListAsync(ct);
        return new("Rechazo de cotizaciones por tipo de equipo", "¿En qué tipo de equipo se rechazan más las cotizaciones? (mínimo 5 respuestas)", "GROUP BY + HAVING",
            ["Tipo de equipo", "Respondidas", "Rechazadas", "% rechazo"], [false, true, true, true],
            [.. rows.Select(r => new ReportRow(null, [r.Type, I(r.Answered), I(r.Rejected), N(100.0 * r.Rejected / r.Answered)]))],
            query.ToQueryString());
    }

    /// <summary>Subquery in WHERE: customers who paid more than the average customer.</summary>
    public async Task<ReportResult> TopCustomersAsync(CancellationToken ct)
    {
        var paid = db.Payments.Join(db.ServiceOrders, p => p.ServiceOrderId, o => o.Id, (p, o) => new { o.CustomerId, p.Amount });
        var perCustomer = paid.GroupBy(x => x.CustomerId).Select(g => g.Sum(x => x.Amount));
        var query = db.Customers
            .Select(c => new
            {
                c.Id,
                c.Name,
                Orders = db.ServiceOrders.Count(o => o.CustomerId == c.Id),
                Total = paid.Where(x => x.CustomerId == c.Id).Sum(x => (decimal?)x.Amount) ?? 0m,
            })
            .Where(c => c.Total > perCustomer.Average())
            .OrderByDescending(c => c.Total);

        var rows = await query.ToListAsync(ct);
        return new("Mejores clientes", "¿Qué clientes han pagado más que el cliente promedio?", "Subconsulta en WHERE",
            ["Cliente", "Órdenes", "Total pagado (₡)"], [false, true, true],
            [.. rows.Select(r => new ReportRow($"/taller/clientes/{r.Id}", [r.Name, I(r.Orders), N(r.Total)]))],
            query.ToQueryString());
    }

    /// <summary>NOT EXISTS: open orders with no status change in the last 7 days.</summary>
    public async Task<ReportResult> StalledAsync(CancellationToken ct)
    {
        var cutoff = Now.AddDays(-7);
        var query = db.ServiceOrders
            .Where(o => !Closed.Contains(o.Status) && !db.StatusChanges.Any(h => h.ServiceOrderId == o.Id && h.AtUtc >= cutoff))
            .Join(db.Customers, o => o.CustomerId, c => c.Id, (o, c) => new
            {
                o.Id,
                Customer = c.Name,
                o.Status,
                LastChange = db.StatusChanges.Where(h => h.ServiceOrderId == o.Id).Max(h => h.AtUtc),
            })
            .OrderBy(x => x.LastChange);

        var rows = await query.ToListAsync(ct);
        return new("Órdenes estancadas", "¿Qué órdenes abiertas no se han movido en 7 días?", "NOT EXISTS",
            ["Orden", "Cliente", "Estado", "Último cambio", "Días"], [false, false, false, false, true],
            [.. rows.Select(r => new ReportRow($"/taller/ordenes/{r.Id}",
                [OrderCode.Format(r.Id), r.Customer, Labels.Of(r.Status), r.LastChange.Day(), I((int)(Now - r.LastChange).TotalDays)]))],
            query.ToQueryString());
    }

    /// <summary>The SQL view v_OrderBalances: devices ready to pick up whose customer still owes money.</summary>
    public async Task<ReportResult> BalancesAsync(CancellationToken ct)
    {
        var query = db.OrderBalances
            .Join(db.ServiceOrders, b => b.ServiceOrderId, o => o.Id, (b, o) => new { b, o })
            .Join(db.Customers, x => x.o.CustomerId, c => c.Id, (x, c) => new { x.b, x.o.Status, Customer = c.Name, c.Phone })
            .Where(x => x.Status == OrderStatus.Ready && x.b.Balance > 0)
            .OrderByDescending(x => x.b.Balance);

        var rows = await query.ToListAsync(ct);
        return new("Saldos pendientes de equipos listos", "¿A qué clientes con el equipo listo hay que cobrarles, y cuánto?", "Vista SQL",
            ["Orden", "Cliente", "Teléfono", "A cobrar (₡)", "Pagado (₡)", "Saldo (₡)"], [false, false, false, true, true, true],
            [.. rows.Select(r => new ReportRow($"/taller/ordenes/{r.b.ServiceOrderId}",
                [OrderCode.Format(r.b.ServiceOrderId), r.Customer, r.Phone, N(r.b.AmountDue), N(r.b.Paid), N(r.b.Balance)]))],
            query.ToQueryString());
    }

    public sealed class LatestActivityRow
    {
        public int OrderId { get; set; }
        public string Customer { get; set; } = "";
        public string Status { get; set; } = "";
        public DateTime AtUtc { get; set; }
        public string ByName { get; set; } = "";
    }

    /// <summary>ROW_NUMBER(): the latest status change of each open order.</summary>
    public async Task<ReportResult> LatestActivityAsync(CancellationToken ct)
    {
        var (rows, sql) = await LatestActivityRowsAsync(50, ct);
        return new("Último movimiento de cada orden abierta", "¿Qué fue lo último que pasó con cada orden abierta, y quién lo hizo?", "ROW_NUMBER()",
            ["Orden", "Cliente", "Estado", "Cuándo", "Quién"], [false, false, false, false, false],
            [.. rows.Select(r => new ReportRow($"/taller/ordenes/{r.OrderId}",
                [OrderCode.Format(r.OrderId), r.Customer, Labels.Of(Enum.Parse<OrderStatus>(r.Status)), r.AtUtc.Short(), r.ByName]))],
            sql);
    }

    /// <summary>ROW_NUMBER(): the latest change of each open order, newest first (also used by the dashboard).</summary>
    public async Task<(IReadOnlyList<LatestActivityRow> Rows, string Sql)> LatestActivityRowsAsync(int top, CancellationToken ct)
    {
        FormattableString sql = $"""
            WITH ranked AS (
                SELECT h.ServiceOrderId, h.[To] AS Status, h.AtUtc, h.ByName,
                       ROW_NUMBER() OVER (PARTITION BY h.ServiceOrderId ORDER BY h.AtUtc DESC, h.Id DESC) AS rn
                FROM dbo.StatusChanges AS h
            )
            SELECT TOP ({top}) r.ServiceOrderId AS OrderId, c.Name AS Customer, r.Status, r.AtUtc, r.ByName
            FROM ranked AS r
            JOIN dbo.ServiceOrders AS o ON o.Id = r.ServiceOrderId
            JOIN dbo.Customers AS c ON c.Id = o.CustomerId
            WHERE r.rn = 1 AND o.Status NOT IN (N'Delivered', N'Cancelled', N'Abandoned')
            ORDER BY r.AtUtc DESC
            """;
        var rows = await db.Database.SqlQuery<LatestActivityRow>(sql).ToListAsync(ct);
        foreach (var r in rows) r.AtUtc = DateTime.SpecifyKind(r.AtUtc, DateTimeKind.Utc);
        return (rows, Show(sql));
    }

    public sealed class BottleneckRow
    {
        public string Status { get; set; } = "";
        public int Times { get; set; }
        public double AvgHours { get; set; }
        public double MaxHours { get; set; }
    }

    /// <summary>LAG() in a CTE: how long orders stay in each status (time between one change and the previous one).</summary>
    public async Task<ReportResult> BottlenecksAsync(CancellationToken ct)
    {
        var since = Now.AddDays(-90);
        FormattableString sql = $"""
            WITH steps AS (
                SELECT h.[From] AS Status, h.AtUtc,
                       DATEDIFF(minute, LAG(h.AtUtc) OVER (PARTITION BY h.ServiceOrderId ORDER BY h.AtUtc, h.Id), h.AtUtc) AS Minutes
                FROM dbo.StatusChanges AS h
            )
            SELECT s.Name AS Status, COUNT(*) AS Times,
                   AVG(CAST(steps.Minutes AS float)) / 60.0 AS AvgHours,
                   MAX(CAST(steps.Minutes AS float)) / 60.0 AS MaxHours
            FROM steps
            JOIN dbo.OrderStatuses AS s ON s.Code = steps.Status
            WHERE steps.Minutes IS NOT NULL AND steps.AtUtc >= {since}
            GROUP BY s.Name, s.SortOrder
            ORDER BY s.SortOrder
            """;
        var rows = await db.Database.SqlQuery<BottleneckRow>(sql).ToListAsync(ct);
        return new("Cuellos de botella", "¿Cuánto tiempo pasan las órdenes en cada estado? (últimos 90 días)", "LAG() + CTE",
            ["Estado", "Veces", "Promedio (horas)", "Máximo (horas)"], [false, true, true, true],
            [.. rows.Select(r => new ReportRow(null, [r.Status, I(r.Times), N(r.AvgHours), N(r.MaxHours)]))],
            Show(sql));
    }

    public sealed class RepairTimeRow
    {
        public string DeviceType { get; set; } = "";
        public int Delivered { get; set; }
        public double MedianDays { get; set; }
        public double AvgDays { get; set; }
    }

    /// <summary>PERCENTILE_CONT: median days from reception to delivery per device type (the median ignores outliers).</summary>
    public async Task<ReportResult> RepairTimesAsync(CancellationToken ct)
    {
        var since = Now.AddDays(-180);
        FormattableString sql = $"""
            SELECT DISTINCT o.DeviceType,
                   COUNT(*) OVER (PARTITION BY o.DeviceType) AS Delivered,
                   PERCENTILE_CONT(0.5) WITHIN GROUP (ORDER BY DATEDIFF(hour, o.CreatedAtUtc, o.DeliveredAtUtc) / 24.0)
                       OVER (PARTITION BY o.DeviceType) AS MedianDays,
                   AVG(CAST(DATEDIFF(hour, o.CreatedAtUtc, o.DeliveredAtUtc) AS float) / 24.0) OVER (PARTITION BY o.DeviceType) AS AvgDays
            FROM dbo.ServiceOrders AS o
            WHERE o.Status = N'Delivered' AND o.QuoteDecision = N'Approved' AND o.DeliveredAtUtc >= {since}
            ORDER BY MedianDays DESC
            """;
        var rows = await db.Database.SqlQuery<RepairTimeRow>(sql).ToListAsync(ct);
        return new("Tiempo de reparación por tipo de equipo", "¿Cuántos días tarda una reparación, de la recepción a la entrega? (últimos 6 meses)", "PERCENTILE_CONT",
            ["Tipo de equipo", "Entregadas", "Mediana (días)", "Promedio (días)"], [false, true, true, true],
            [.. rows.Select(r => new ReportRow(null, [r.DeviceType, I(r.Delivered), N(r.MedianDays), N(r.AvgDays)]))],
            Show(sql));
    }

    public sealed class CashRow
    {
        public DateTime Day { get; set; }
        public int Payments { get; set; }
        public decimal Amount { get; set; }
        public decimal RunningTotal { get; set; }
    }

    /// <summary>
    /// CTE + GENERATE_SERIES + LEFT JOIN + SUM() OVER: income per Costa Rica day for the last 30 days, with the
    /// days without payments shown as 0 and a running total.
    /// </summary>
    public async Task<ReportResult> CashAsync(CancellationToken ct)
    {
        var (rows, sql) = await CashRowsAsync(30, ct);
        return new("Caja de los últimos 30 días", "¿Cuánto entró cada día y cuánto va acumulado? (incluye los días sin pagos)", "CTE + GENERATE_SERIES + SUM() OVER",
            ["Día", "Pagos", "Ingresos (₡)", "Acumulado (₡)"], [false, true, true, true],
            [.. rows.Select(r => new ReportRow(null, [r.Day.ToString("ddd d MMM", CostaRicaTime.Culture), I(r.Payments), N(r.Amount), N(r.RunningTotal)]))],
            sql);
    }

    /// <summary>The cash rows (newest day first) for the last <paramref name="days"/> Costa Rica days.</summary>
    public async Task<(IReadOnlyList<CashRow> Rows, string Sql)> CashRowsAsync(int days, CancellationToken ct)
    {
        var today = Now.ToCostaRica().Date;
        var firstDay = today.AddDays(-(days - 1));
        var startUtc = firstDay - CostaRicaTime.Offset;
        FormattableString sql = $"""
            WITH days AS (
                SELECT CAST(DATEADD(day, s.value, {firstDay}) AS date) AS Day
                FROM GENERATE_SERIES(0, {days - 1}) AS s
            ), income AS (
                SELECT CAST(DATEADD(hour, -6, p.AtUtc) AS date) AS Day, COUNT(*) AS Payments, SUM(p.Amount) AS Amount
                FROM dbo.Payments AS p
                WHERE p.AtUtc >= {startUtc}
                GROUP BY CAST(DATEADD(hour, -6, p.AtUtc) AS date)
            )
            SELECT CAST(d.Day AS datetime2) AS Day,
                   COALESCE(i.Payments, 0) AS Payments,
                   CAST(COALESCE(i.Amount, 0) AS decimal(18, 2)) AS Amount,
                   CAST(SUM(COALESCE(i.Amount, 0)) OVER (ORDER BY d.Day ROWS UNBOUNDED PRECEDING) AS decimal(18, 2)) AS RunningTotal
            FROM days AS d
            LEFT JOIN income AS i ON i.Day = d.Day
            ORDER BY d.Day DESC
            """;
        var rows = await db.Database.SqlQuery<CashRow>(sql).ToListAsync(ct);
        return (rows, Show(sql));
    }

    public sealed class ChainRow
    {
        public int Id { get; set; }
        public int? ParentOrderId { get; set; }
        public int Depth { get; set; }
        public string Status { get; set; } = "";
        public DateTime CreatedAtUtc { get; set; }
    }

    /// <summary>Recursive CTE: climbs to the original order, then walks down every warranty return under it.</summary>
    public async Task<(IReadOnlyList<ChainRow> Rows, string Sql)> WarrantyChainAsync(int orderId, CancellationToken ct)
    {
        FormattableString sql = $"""
            WITH up AS (
                SELECT o.Id, o.ParentOrderId, 0 AS Level FROM dbo.ServiceOrders AS o WHERE o.Id = {orderId}
                UNION ALL
                SELECT p.Id, p.ParentOrderId, up.Level + 1 FROM dbo.ServiceOrders AS p JOIN up ON p.Id = up.ParentOrderId
            ), root AS (
                SELECT TOP (1) Id FROM up ORDER BY Level DESC
            ), chain AS (
                SELECT o.Id, o.ParentOrderId, 0 AS Depth FROM dbo.ServiceOrders AS o WHERE o.Id = (SELECT Id FROM root)
                UNION ALL
                SELECT c.Id, c.ParentOrderId, chain.Depth + 1 FROM dbo.ServiceOrders AS c JOIN chain ON c.ParentOrderId = chain.Id
            )
            SELECT chain.Id, chain.ParentOrderId, chain.Depth, o.Status, o.CreatedAtUtc
            FROM chain JOIN dbo.ServiceOrders AS o ON o.Id = chain.Id
            ORDER BY chain.Depth, o.CreatedAtUtc
            """;
        var rows = await db.Database.SqlQuery<ChainRow>(sql).ToListAsync(ct);
        return (rows, Show(sql));
    }

    public sealed class TimelineRow
    {
        public DateTime AtUtc { get; set; }
        public int OrderId { get; set; }
        public string Kind { get; set; } = "";
        public string Detail { get; set; } = "";
        public decimal? Amount { get; set; }
    }

    /// <summary>UNION ALL: a customer's status changes and payments in one timeline.</summary>
    public async Task<(IReadOnlyList<TimelineRow> Rows, string Sql)> CustomerTimelineAsync(int customerId, CancellationToken ct)
    {
        FormattableString sql = $"""
            SELECT h.AtUtc, o.Id AS OrderId, N'Estado' AS Kind, s.Name AS Detail, CAST(NULL AS decimal(18, 2)) AS Amount
            FROM dbo.StatusChanges AS h
            JOIN dbo.ServiceOrders AS o ON o.Id = h.ServiceOrderId
            JOIN dbo.OrderStatuses AS s ON s.Code = h.[To]
            WHERE o.CustomerId = {customerId}
            UNION ALL
            SELECT p.AtUtc, o.Id, N'Pago', p.Method, p.Amount
            FROM dbo.Payments AS p
            JOIN dbo.ServiceOrders AS o ON o.Id = p.ServiceOrderId
            WHERE o.CustomerId = {customerId}
            ORDER BY AtUtc DESC
            """;
        var rows = await db.Database.SqlQuery<TimelineRow>(sql).ToListAsync(ct);
        foreach (var r in rows)
        {
            r.AtUtc = DateTime.SpecifyKind(r.AtUtc, DateTimeKind.Utc);
            if (r.Kind == "Pago" && Enum.TryParse<PaymentMethod>(r.Detail, out var method)) r.Detail = Labels.Of(method);
        }
        return (rows, Show(sql));
    }

    public sealed class CustomerMatch
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public string Phone { get; set; } = "";
    }

    /// <summary>UNION (without duplicates): customers matching by name, by phone, or by a device's serial number.</summary>
    public async Task<(IReadOnlyList<CustomerMatch> Rows, string Sql)> FindCustomersAsync(string text, CancellationToken ct)
    {
        var digits = new string(text.Where(char.IsAsciiDigit).ToArray());
        var byName = Contains(text.Trim());
        string? byPhone = digits.Length >= 4 ? Contains(digits) : null;
        var bySerial = Contains(text.Trim().ToUpperInvariant());
        FormattableString sql = $"""
            SELECT c.Id, c.Name, c.Phone FROM dbo.Customers AS c WHERE c.Name LIKE {byName} ESCAPE N'\'
            UNION
            SELECT c.Id, c.Name, c.Phone FROM dbo.Customers AS c WHERE c.Phone LIKE {byPhone} ESCAPE N'\'
            UNION
            SELECT c.Id, c.Name, c.Phone FROM dbo.Customers AS c
            JOIN dbo.ServiceOrders AS o ON o.CustomerId = c.Id
            WHERE o.SerialNumber LIKE {bySerial} ESCAPE N'\'
            ORDER BY Name
            """;
        var rows = await db.Database.SqlQuery<CustomerMatch>(sql).ToListAsync(ct);
        return (rows, Show(sql));
    }

    /// <summary>A LIKE pattern for "contains", with the user's %, _ and [ taken literally.</summary>
    private static string Contains(string text) => "%" + LikeSpecial().Replace(text, @"\$0") + "%";

    [GeneratedRegex(@"[\\%_\[]")]
    private static partial Regex LikeSpecial();

    /// <summary>The SQL as it was sent: the values are parameters (@p0, @p1…), never part of the text.</summary>
    private static string Show(FormattableString sql) =>
        string.Format(CultureInfo.InvariantCulture, sql.Format, [.. Enumerable.Range(0, sql.ArgumentCount).Select(i => (object)$"@p{i}")]);
}

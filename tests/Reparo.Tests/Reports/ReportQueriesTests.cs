using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Reparo.Web.Areas.Taller.Queries;
using Reparo.Web.Domain;

namespace Reparo.Tests.Reports;

/// <summary>Every report against the known shop history in <see cref="ReportsFixture"/>.</summary>
public class ReportQueriesTests(ReportsFixture data) : IClassFixture<ReportsFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<ReportResult> Run(string slug)
    {
        await using var db = data.Database.CreateContext();
        return await data.Reports(db).RunAsync(slug, Ct);
    }

    private static List<string[]> Cells(ReportResult r) => [.. r.Rows.Select(x => x.Cells)];
    private string Code(string name) => data.Orders[name].Code;

    [Fact]
    public async Task Workload_lists_every_technician_including_the_one_with_no_orders()
    {
        var r = await Run("carga");
        Assert.Equal([["Técnico", "Activo", "2", "0"], ["Ocioso", "Activo", "0", "0"]], Cells(r));
        Assert.Contains("LEFT JOIN", r.Sql);
    }

    [Fact]
    public async Task Status_counts_include_the_empty_statuses()
    {
        var r = await Run("estados");
        var counts = Cells(r).ToDictionary(c => c[0], c => c[1]);

        Assert.Equal(Enum.GetValues<OrderStatus>().Length, counts.Count);
        Assert.Equal("2", counts["Recibido"]);
        Assert.Equal("5", counts["Entregado"]);
        Assert.Equal("0", counts["Esperando repuestos"]);
        Assert.Contains("RIGHT JOIN", r.Sql);
    }

    [Fact]
    public async Task Repeat_faults_groups_by_model_and_keeps_only_three_or_more_in_ninety_days()
    {
        var r = await Run("fallas-repetidas");
        var row = Assert.Single(r.Rows).Cells;

        Assert.Equal(["Lenovo", "IdeaPad 3", "4", "1"], row[..4]);
        Assert.Contains("HAVING", r.Sql);
    }

    [Fact]
    public async Task Rejections_need_five_answers_per_device_type()
    {
        var r = await Run("rechazos");
        Assert.Equal([["Celular", "5", "3", "60,0"]], Cells(r));
        Assert.Contains("HAVING", r.Sql);
    }

    [Fact]
    public async Task Top_customers_paid_more_than_the_average_customer()
    {
        var r = await Run("mejores-clientes");
        var row = Assert.Single(r.Rows).Cells;

        Assert.Equal("Luis Castro", row[0]);
        Assert.Equal(33900m.ToString("N2", Reparo.Web.Infrastructure.CostaRicaTime.Culture), row[2]);
        Assert.Contains("AVG", r.Sql);
    }

    [Fact]
    public async Task Stalled_orders_are_open_orders_without_changes_in_seven_days()
    {
        var r = await Run("estancadas");
        Assert.Equal(new[] { Code("O2"), Code("O5"), Code("O6") }.Order(), Cells(r).Select(c => c[0]).Order());
        Assert.Contains("NOT EXISTS", r.Sql);
    }

    [Fact]
    public async Task Balances_view_finds_the_ready_device_that_owes_the_diagnosis_fee()
    {
        var r = await Run("saldos");
        var row = Assert.Single(r.Rows).Cells;

        Assert.Equal(Code("O5"), row[0]);
        Assert.Contains("v_OrderBalances", r.Sql);
    }

    [Fact]
    public async Task Balances_view_agrees_with_the_domain_for_every_order()
    {
        await using var db = data.Database.CreateContext();
        var view = await db.OrderBalances.ToDictionaryAsync(b => b.ServiceOrderId, Ct);
        var orders = await db.ServiceOrders.Include(o => o.QuoteLines).Include(o => o.Payments).ToListAsync(Ct);

        Assert.Equal(orders.Count, view.Count);
        foreach (var o in orders)
            Assert.Equal((o.AmountDue, o.Paid, o.Balance), (view[o.Id].AmountDue, view[o.Id].Paid, view[o.Id].Balance));
    }

    [Fact]
    public async Task Latest_activity_shows_one_row_per_open_order_with_its_current_status()
    {
        var r = await Run("actividad");
        var byCode = Cells(r).ToDictionary(c => c[0], c => c[2]);

        Assert.Equal(4, byCode.Count);
        Assert.Equal("En diagnóstico", byCode[Code("O2")]);
        Assert.Equal("Listo para retirar", byCode[Code("O5")]);
        Assert.Contains("ROW_NUMBER()", r.Sql);
    }

    [Fact]
    public async Task Bottlenecks_measure_time_between_consecutive_changes()
    {
        var r = await Run("cuellos");
        var ready = Assert.Single(Cells(r), c => c[0] == "Listo para retirar");

        Assert.Equal(["Listo para retirar", "1", "48,0", "48,0"], ready); // O3: ready N-52d, delivered N-50d
        Assert.Contains("LAG(", r.Sql);
    }

    [Fact]
    public async Task Repair_times_use_the_median_per_device_type()
    {
        var r = await Run("tiempos");
        var rows = Cells(r).ToDictionary(c => c[0]);

        Assert.Equal(["Laptop", "1", "10,0", "10,0"], rows["Laptop"]);
        Assert.Equal(["Celular", "2", "7,5", "7,5"], rows["Celular"]);
        Assert.Contains("PERCENTILE_CONT", r.Sql);
    }

    [Fact]
    public async Task Cash_has_thirty_days_including_the_empty_ones_and_a_running_total()
    {
        var r = await Run("caja");
        var rows = Cells(r);

        Assert.Equal(30, rows.Count);
        var paidDay = Assert.Single(rows, c => c[1] != "0");
        Assert.Equal("2", paidDay[1]);
        Assert.StartsWith("1", paidDay[2]); // 1 500,00
        Assert.Equal(paidDay[2], rows[0][3]); // today's running total = everything in the period
        Assert.Contains("GENERATE_SERIES", r.Sql);
        Assert.Contains("OVER (ORDER BY", r.Sql);
    }

    [Theory]
    [InlineData("O6")]
    [InlineData("O3")]
    public async Task Warranty_chain_finds_the_original_and_its_returns_from_any_link(string from)
    {
        await using var db = data.Database.CreateContext();
        var (rows, sql) = await ReportsFixture.WarrantyChainFor(db).WarrantyChainAsync(data.Orders[from].Id, Ct);

        Assert.Equal([(data.Orders["O3"].Id, 0), (data.Orders["O6"].Id, 1)], rows.Select(x => (x.Id, x.Depth)));
        Assert.Contains("UNION ALL", sql);
    }

    [Fact]
    public async Task Customer_timeline_merges_status_changes_and_payments_newest_first()
    {
        await using var db = data.Database.CreateContext();
        var (rows, _) = await ReportsFixture.CustomerQueriesFor(db).CustomerTimelineAsync(data.Customers["luis"].Id, Ct);

        Assert.Equal(6 + 4 + 1, rows.Count); // O4: 6 changes, O5: 4 changes, O4: 1 payment
        Assert.Single(rows, x => x.Kind == "Pago" && x.Detail == "Efectivo" && x.Amount == 33900m);
        Assert.Equal(rows.OrderByDescending(x => x.AtUtc).Select(x => x.AtUtc), rows.Select(x => x.AtUtc));
    }

    [Theory]
    [InlineData("mora", "Ana Mora")]          // name and a device serial both match: UNION returns her once
    [InlineData("8888-0002", "Luis Castro")]  // phone, typed with a dash
    [InlineData("a54-1", "Luis Castro")]      // a device's serial number
    public async Task Customer_search_matches_name_phone_or_serial_without_duplicates(string q, string expected)
    {
        await using var db = data.Database.CreateContext();
        var (rows, sql) = await ReportsFixture.CustomerQueriesFor(db).FindCustomersAsync(q, Ct);

        Assert.Equal([expected], rows.Select(x => x.Name));
        Assert.Contains("UNION", sql);
    }

    [Theory]
    [InlineData("O'Brien'--")]
    [InlineData("'; DROP TABLE Customers;--")]
    [InlineData("%")]
    [InlineData("_")]
    [InlineData("[a-z]")]
    public async Task Customer_search_treats_quotes_and_like_wildcards_as_plain_text(string q)
    {
        await using var db = data.Database.CreateContext();
        var (rows, _) = await ReportsFixture.CustomerQueriesFor(db).FindCustomersAsync(q, Ct);

        Assert.Empty(rows);
        Assert.Equal(3, await db.Customers.CountAsync(Ct));
    }

    [Fact]
    public async Task Privacy_procedure_anonymizes_only_customers_without_open_or_recent_orders()
    {
        await using var db = data.Database.CreateContext();
        await using var tx = await db.Database.BeginTransactionAsync(Ct);
        var count = new SqlParameter("@Count", SqlDbType.Int) { Direction = ParameterDirection.Output };

        await db.Database.ExecuteSqlAsync($"EXEC dbo.AnonymizeInactiveCustomers @Years = {0}, @Now = {ReportsFixture.N}, @Count = {count} OUTPUT", Ct);

        Assert.Equal(1, count.Value); // Sofía: all her orders are closed; Ana and Luis have open ones
        var sofia = await db.Customers.AsNoTracking().SingleAsync(c => c.Id == data.Customers["sofia"].Id, Ct);
        Assert.Equal(("Cliente anonimizado", "00000000"), (sofia.Name, sofia.Phone));
        await tx.RollbackAsync(Ct);
    }

    [Fact]
    public async Task Pins_of_orders_closed_long_ago_are_deleted_in_bulk()
    {
        await using var db = data.Database.CreateContext();
        await using var tx = await db.Database.BeginTransactionAsync(Ct);
        var cutoff = ReportsFixture.N - ServiceOrder.TrackingClosesAfter;

        var deleted = await db.TrackingAccesses
            .Where(t => db.ServiceOrders.Any(o => o.Id == t.ServiceOrderId && o.Status == OrderStatus.Delivered && o.UpdatedAtUtc < cutoff))
            .ExecuteDeleteAsync(Ct);

        Assert.Equal(1, deleted); // O7
        await tx.RollbackAsync(Ct);
    }
}

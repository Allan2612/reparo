using Reparo.Web.Domain;

namespace Reparo.Tests.Domain;

public class ServiceOrderTests
{
    private static readonly DateTime T0 = new(2026, 12, 2, 15, 0, 0, DateTimeKind.Utc);

    internal static ServiceOrder NewOrder() => new(
        new Customer("Ana Solís", "8888-1234"),
        new DeviceInfo("Laptop", "Lenovo", "IdeaPad 3"),
        "No enciende",
        "Cargador",
        "recepcion",
        T0);

    /// <summary>Walks a new order to the requested status along the happy path.</summary>
    internal static ServiceOrder OrderAt(OrderStatus status, bool approve = true)
    {
        var o = NewOrder();
        if (status == OrderStatus.Received) return o;
        o.ChangeStatus(OrderStatus.Diagnosing, "tecnico", T0);
        if (status == OrderStatus.Diagnosing) return o;
        o.SetDiagnosis("Puerto de carga dañado");
        o.AddQuoteLine(QuoteLineKind.Part, "Puerto de carga", 1, 15000m);
        o.ChangeStatus(OrderStatus.AwaitingApproval, "tecnico", T0);
        if (status == OrderStatus.AwaitingApproval) return o;
        o.DecideQuote(approve, "cliente", T0);
        o.ChangeStatus(approve ? OrderStatus.InRepair : OrderStatus.Ready, "tecnico", T0);
        if (status is OrderStatus.InRepair || (status == OrderStatus.Ready && !approve)) return o;
        o.ChangeStatus(OrderStatus.Ready, "tecnico", T0);
        if (status == OrderStatus.Ready) return o;
        o.ChangeStatus(OrderStatus.Delivered, "recepcion", T0.AddDays(3));
        return o;
    }

    [Fact]
    public void New_order_starts_received_with_one_history_entry()
    {
        var o = NewOrder();

        Assert.Equal(OrderStatus.Received, o.Status);
        var first = Assert.Single(o.History);
        Assert.Null(first.From);
        Assert.Equal(OrderStatus.Received, first.To);
        Assert.Equal("recepcion", first.By);
    }

    [Fact]
    public void Happy_path_with_approved_quote_reaches_delivered_and_records_every_step()
    {
        var o = OrderAt(OrderStatus.Delivered);

        Assert.Equal(OrderStatus.Delivered, o.Status);
        Assert.Equal(T0.AddDays(3), o.DeliveredAtUtc);
        Assert.Equal(
            [OrderStatus.Received, OrderStatus.Diagnosing, OrderStatus.AwaitingApproval, OrderStatus.InRepair, OrderStatus.Ready, OrderStatus.Delivered],
            o.History.Select(h => h.To));
    }

    [Fact]
    public void Rejected_quote_goes_straight_to_ready_and_cannot_be_repaired()
    {
        var o = OrderAt(OrderStatus.AwaitingApproval);
        o.DecideQuote(approve: false, "cliente", T0);

        Assert.Equal([OrderStatus.Ready], o.NextStatuses());
        Assert.Throws<DomainException>(() => o.ChangeStatus(OrderStatus.InRepair, "tecnico", T0));
    }

    [Theory]
    [InlineData(OrderStatus.Received, OrderStatus.InRepair)]
    [InlineData(OrderStatus.Received, OrderStatus.Delivered)]
    [InlineData(OrderStatus.Diagnosing, OrderStatus.Received)]
    [InlineData(OrderStatus.InRepair, OrderStatus.Delivered)]
    [InlineData(OrderStatus.Ready, OrderStatus.InRepair)]
    [InlineData(OrderStatus.Delivered, OrderStatus.Ready)]
    public void Transitions_outside_the_table_are_rejected(OrderStatus from, OrderStatus to)
    {
        var o = OrderAt(from);
        var before = o.History.Count;

        Assert.Throws<DomainException>(() => o.ChangeStatus(to, "tecnico", T0));
        Assert.Equal(from, o.Status);
        Assert.Equal(before, o.History.Count);
    }

    [Fact]
    public void Quote_cannot_be_sent_without_diagnosis_or_lines()
    {
        var o = OrderAt(OrderStatus.Diagnosing);
        Assert.Throws<DomainException>(() => o.ChangeStatus(OrderStatus.AwaitingApproval, "tecnico", T0));

        o.SetDiagnosis("Pantalla rota");
        Assert.Throws<DomainException>(() => o.ChangeStatus(OrderStatus.AwaitingApproval, "tecnico", T0));

        o.AddQuoteLine(QuoteLineKind.Labor, "Cambio de pantalla", 1, 10000m);
        o.ChangeStatus(OrderStatus.AwaitingApproval, "tecnico", T0);
        Assert.Equal(OrderStatus.AwaitingApproval, o.Status);
    }

    [Fact]
    public void Cannot_leave_awaiting_approval_without_the_customers_answer()
    {
        var o = OrderAt(OrderStatus.AwaitingApproval);

        Assert.Empty(o.NextStatuses());
        var ex = Assert.Throws<DomainException>(() => o.ChangeStatus(OrderStatus.InRepair, "tecnico", T0));
        Assert.Contains("respuesta del cliente", ex.Message);
    }

    [Theory]
    [InlineData(OrderStatus.Received)]
    [InlineData(OrderStatus.AwaitingApproval)]
    [InlineData(OrderStatus.InRepair)]
    public void Quote_is_only_editable_while_diagnosing(OrderStatus status)
    {
        var o = OrderAt(status);
        Assert.Throws<DomainException>(() => o.AddQuoteLine(QuoteLineKind.Part, "Batería", 1, 1000m));
    }

    [Fact]
    public void Quote_can_be_answered_only_once_and_only_while_awaiting()
    {
        Assert.Throws<DomainException>(() => OrderAt(OrderStatus.Diagnosing).DecideQuote(true, "cliente", T0));

        var o = OrderAt(OrderStatus.AwaitingApproval);
        o.DecideQuote(true, "cliente", T0);
        Assert.Equal(QuoteDecision.Approved, o.QuoteDecision);
        Assert.Equal("cliente", o.QuoteDecidedBy);
        Assert.Throws<DomainException>(() => o.DecideQuote(false, "cliente", T0));
    }

    [Fact]
    public void Totals_add_13_percent_tax_rounded_half_away_from_zero()
    {
        var o = OrderAt(OrderStatus.Diagnosing);
        o.AddQuoteLine(QuoteLineKind.Part, "Tornillo", 3, 0.05m);   // 0.15
        o.AddQuoteLine(QuoteLineKind.Labor, "Revisión", 1, 0.35m);  // 0.35  -> subtotal 0.50

        Assert.Equal(0.50m, o.Subtotal);
        Assert.Equal(0.07m, o.Tax);   // 0.065 rounds up, not to even (0.06)
        Assert.Equal(0.57m, o.Total);
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(1, -1)]
    [InlineData(1, 10.555)]
    public void Invalid_quote_lines_are_rejected(int quantity, double price)
    {
        var o = OrderAt(OrderStatus.Diagnosing);
        Assert.Throws<DomainException>(() => o.AddQuoteLine(QuoteLineKind.Part, "Pieza", quantity, (decimal)price));
    }

    [Fact]
    public void Diagnosis_is_locked_once_the_quote_is_sent()
    {
        var o = OrderAt(OrderStatus.AwaitingApproval);
        Assert.Throws<DomainException>(() => o.SetDiagnosis("Otra cosa"));
    }
}

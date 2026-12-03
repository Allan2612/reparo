using Reparo.Web.Domain;

namespace Reparo.Tests.Domain;

public class ServiceOrderTests
{
    internal static readonly DateTime T0 = new(2026, 12, 2, 15, 0, 0, DateTimeKind.Utc);
    internal static readonly Actor Reception = new("u-reception", "Recepción");
    internal static readonly Actor Tech = new("u-tech", "Técnico");

    internal static ServiceOrder NewOrder(decimal diagnosisFee = 5000m) => new(
        new Customer("Ana Solís", "8888-1234"),
        new DeviceInfo("Laptop", "Lenovo", "IdeaPad 3", "pf-123"),
        "No enciende",
        "Cargador",
        diagnosisFee,
        Reception,
        T0);

    /// <summary>Walks a new order to the requested status along the main path (one hour per step).</summary>
    internal static ServiceOrder OrderAt(OrderStatus status, bool approve = true, Actor? by = null)
    {
        var actor = by ?? Tech;
        var t = T0;
        var o = NewOrder();
        if (status == OrderStatus.Received) return o;
        o.ChangeStatus(OrderStatus.Diagnosing, actor, t = t.AddHours(1));
        if (status == OrderStatus.Diagnosing) return o;
        o.SetDiagnosis("Puerto de carga dañado", t);
        o.AddQuoteLine(QuoteLineKind.Part, "Puerto de carga", 1, 15000m, t);
        o.ChangeStatus(OrderStatus.AwaitingApproval, actor, t = t.AddHours(1));
        if (status == OrderStatus.AwaitingApproval) return o;
        o.DecideQuote(approve, DecisionChannel.Web, null, t = t.AddHours(1));
        if (approve)
        {
            o.ChangeStatus(OrderStatus.InRepair, actor, t = t.AddHours(1));
            if (status == OrderStatus.InRepair) return o;
        }
        o.ChangeStatus(OrderStatus.Ready, actor, t = t.AddHours(1));
        if (status == OrderStatus.Ready) return o;
        o.AddPayment(PaymentKind.Final, PaymentMethod.Sinpe, o.Balance, actor, t);
        o.ChangeStatus(OrderStatus.Delivered, actor, t.AddDays(1));
        return o;
    }

    [Fact]
    public void New_order_starts_received_with_one_history_entry_and_the_current_tax_rate()
    {
        var o = NewOrder();

        Assert.Equal(OrderStatus.Received, o.Status);
        Assert.Equal(ServiceOrder.CurrentTaxRate, o.TaxRate);
        Assert.Equal("PF-123", o.SerialNumber);
        var first = Assert.Single(o.History);
        Assert.Null(first.From);
        Assert.Equal(OrderStatus.Received, first.To);
        Assert.Equal(("u-reception", "Recepción"), (first.ById, first.ByName));
    }

    [Fact]
    public void Main_path_reaches_delivered_with_warranty_and_records_every_step()
    {
        var o = OrderAt(OrderStatus.Delivered);

        Assert.Equal(OrderStatus.Delivered, o.Status);
        Assert.NotNull(o.DeliveredAtUtc);
        Assert.Equal(ServiceOrder.RepairWarrantyDays, o.WarrantyDays);
        Assert.Equal(0m, o.Balance);
        Assert.Equal(
            [OrderStatus.Received, OrderStatus.Diagnosing, OrderStatus.AwaitingApproval, OrderStatus.InRepair, OrderStatus.Ready, OrderStatus.Delivered],
            o.History.Select(h => h.To));
    }

    [Fact]
    public void Rejected_quote_goes_to_ready_owes_the_diagnosis_fee_and_has_no_warranty()
    {
        var o = OrderAt(OrderStatus.AwaitingApproval);
        o.DecideQuote(approve: false, DecisionChannel.Web, null, T0);

        Assert.Equal([OrderStatus.Ready], o.NextStatuses());
        Assert.Throws<DomainException>(() => o.ChangeStatus(OrderStatus.InRepair, Tech, T0));

        o.ChangeStatus(OrderStatus.Ready, Tech, T0);
        Assert.Equal(5000m, o.AmountDue);
        o.AddPayment(PaymentKind.DiagnosisFee, PaymentMethod.Cash, 5000m, Tech, T0);
        o.ChangeStatus(OrderStatus.Delivered, Tech, T0);
        Assert.Equal(0, o.WarrantyDays);
    }

    [Theory]
    [InlineData(OrderStatus.Received, OrderStatus.InRepair)]
    [InlineData(OrderStatus.Received, OrderStatus.Delivered)]
    [InlineData(OrderStatus.Diagnosing, OrderStatus.Received)]
    [InlineData(OrderStatus.InRepair, OrderStatus.Delivered)]
    [InlineData(OrderStatus.InRepair, OrderStatus.Cancelled)]
    [InlineData(OrderStatus.Ready, OrderStatus.InRepair)]
    [InlineData(OrderStatus.Delivered, OrderStatus.Ready)]
    public void Transitions_outside_the_table_are_rejected_and_change_nothing(OrderStatus from, OrderStatus to)
    {
        var o = OrderAt(from);
        var (history, updated) = (o.History.Count, o.UpdatedAtUtc);

        Assert.Throws<DomainException>(() => o.ChangeStatus(to, Tech, T0.AddDays(5), "nota"));
        Assert.Equal(from, o.Status);
        Assert.Equal(history, o.History.Count);
        Assert.Equal(updated, o.UpdatedAtUtc);
    }

    [Fact]
    public void Quote_cannot_be_sent_without_diagnosis_or_lines()
    {
        var o = OrderAt(OrderStatus.Diagnosing);
        Assert.Throws<DomainException>(() => o.ChangeStatus(OrderStatus.AwaitingApproval, Tech, T0));

        o.SetDiagnosis("Pantalla rota", T0);
        Assert.Throws<DomainException>(() => o.ChangeStatus(OrderStatus.AwaitingApproval, Tech, T0));

        o.AddQuoteLine(QuoteLineKind.Labor, "Cambio de pantalla", 1, 10000m, T0);
        o.ChangeStatus(OrderStatus.AwaitingApproval, Tech, T0);
        Assert.Equal(OrderStatus.AwaitingApproval, o.Status);
    }

    [Fact]
    public void Cannot_leave_awaiting_approval_without_an_answer_except_to_cancel()
    {
        var o = OrderAt(OrderStatus.AwaitingApproval);

        Assert.Equal([OrderStatus.Cancelled], o.NextStatuses());
        var ex = Assert.Throws<DomainException>(() => o.ChangeStatus(OrderStatus.InRepair, Tech, T0));
        Assert.Contains("respuesta del cliente", ex.Message);
    }

    [Fact]
    public void Waiting_for_parts_and_cancelling_need_a_note()
    {
        var repairing = OrderAt(OrderStatus.InRepair);
        Assert.Throws<DomainException>(() => repairing.ChangeStatus(OrderStatus.WaitingForParts, Tech, T0));
        repairing.ChangeStatus(OrderStatus.WaitingForParts, Tech, T0, "Batería pedida");
        repairing.ChangeStatus(OrderStatus.InRepair, Tech, T0);
        Assert.Equal(OrderStatus.InRepair, repairing.Status);

        var received = NewOrder();
        Assert.Throws<DomainException>(() => received.ChangeStatus(OrderStatus.Cancelled, Tech, T0));
        received.ChangeStatus(OrderStatus.Cancelled, Tech, T0, "El cliente desistió");
        Assert.True(received.IsClosed);
    }

    [Fact]
    public void Diagnosis_fee_is_owed_only_once_diagnosis_started()
    {
        var early = NewOrder();
        early.ChangeStatus(OrderStatus.Cancelled, Tech, T0, "Desistió");
        Assert.Equal(0m, early.AmountDue);

        var late = OrderAt(OrderStatus.Diagnosing);
        late.ChangeStatus(OrderStatus.Cancelled, Tech, T0, "Desistió");
        Assert.Equal(5000m, late.AmountDue);
    }

    [Fact]
    public void Approved_quote_owes_the_total_and_deposits_count_toward_it()
    {
        var o = OrderAt(OrderStatus.InRepair);
        Assert.Equal(16950m, o.AmountDue); // 15000 + 13 %

        o.AddPayment(PaymentKind.Deposit, PaymentMethod.Cash, 8000m, Tech, T0);
        Assert.Equal(8950m, o.Balance);
    }

    [Fact]
    public void Cannot_deliver_with_a_pending_balance()
    {
        var o = OrderAt(OrderStatus.Ready);

        var ex = Assert.Throws<DomainException>(() => o.ChangeStatus(OrderStatus.Delivered, Tech, T0));
        Assert.Contains("saldo pendiente", ex.Message);
    }

    [Fact]
    public void Abandoned_only_after_ninety_days_ready()
    {
        var o = OrderAt(OrderStatus.Ready);
        var readyAt = o.StatusChangedAtUtc;
        Assert.Equal(o.History.Last().AtUtc, readyAt);

        Assert.Throws<DomainException>(() => o.ChangeStatus(OrderStatus.Abandoned, Tech, readyAt.AddDays(89)));
        o.ChangeStatus(OrderStatus.Abandoned, Tech, readyAt.AddDays(90));
        Assert.Equal(OrderStatus.Abandoned, o.Status);
    }

    [Theory]
    [InlineData(OrderStatus.Received)]
    [InlineData(OrderStatus.AwaitingApproval)]
    [InlineData(OrderStatus.InRepair)]
    public void Quote_is_only_editable_while_diagnosing(OrderStatus status)
    {
        var o = OrderAt(status);
        Assert.Throws<DomainException>(() => o.AddQuoteLine(QuoteLineKind.Part, "Batería", 1, 1000m, T0));
    }

    [Fact]
    public void Quote_answer_is_recorded_once_with_its_channel()
    {
        Assert.Throws<DomainException>(() => OrderAt(OrderStatus.Diagnosing).DecideQuote(true, DecisionChannel.Web, null, T0));

        var o = OrderAt(OrderStatus.AwaitingApproval);
        Assert.Throws<DomainException>(() => o.DecideQuote(true, DecisionChannel.Phone, null, T0));
        o.DecideQuote(true, DecisionChannel.Phone, "u-admin", T0);

        Assert.Equal((QuoteDecision.Approved, DecisionChannel.Phone, "u-admin"), (o.QuoteDecision, o.QuoteDecisionChannel, o.QuoteDecidedById));
        Assert.Throws<DomainException>(() => o.DecideQuote(false, DecisionChannel.Web, null, T0));
    }

    [Fact]
    public void Web_answer_records_no_staff_member()
    {
        var o = OrderAt(OrderStatus.AwaitingApproval);
        o.DecideQuote(true, DecisionChannel.Web, "ignored", T0);
        Assert.Null(o.QuoteDecidedById);
    }

    [Fact]
    public void Totals_use_the_order_tax_rate_rounded_half_away_from_zero()
    {
        var o = OrderAt(OrderStatus.Diagnosing);
        o.AddQuoteLine(QuoteLineKind.Part, "Tornillo", 3, 0.05m, T0);   // 0.15
        o.AddQuoteLine(QuoteLineKind.Labor, "Revisión", 1, 0.35m, T0);  // 0.35 -> subtotal 0.50

        Assert.Equal(0.50m, o.Subtotal);
        Assert.Equal(0.07m, o.Tax);   // 0.065 rounds up, not to even (0.06)
        Assert.Equal(0.57m, o.Total);
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(1000, 100)]
    [InlineData(1, -1)]
    [InlineData(1, 10.555)]
    public void Invalid_quote_lines_are_rejected(int quantity, double price)
    {
        var o = OrderAt(OrderStatus.Diagnosing);
        Assert.Throws<DomainException>(() => o.AddQuoteLine(QuoteLineKind.Part, "Pieza", quantity, (decimal)price, T0));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(1.001)]
    public void Invalid_payments_are_rejected(double amount)
    {
        var o = OrderAt(OrderStatus.InRepair);
        Assert.Throws<DomainException>(() => o.AddPayment(PaymentKind.Deposit, PaymentMethod.Cash, (decimal)amount, Tech, T0));
    }

    [Fact]
    public void Every_change_moves_updated_at_even_at_the_same_instant()
    {
        var o = OrderAt(OrderStatus.Diagnosing);
        var before = o.UpdatedAtUtc;

        o.AddQuoteLine(QuoteLineKind.Part, "Pieza", 1, 100m, before);
        var afterFirst = o.UpdatedAtUtc;
        o.AddQuoteLine(QuoteLineKind.Part, "Otra", 1, 100m, before);

        Assert.True(afterFirst > before);
        Assert.True(o.UpdatedAtUtc > afterFirst);
    }

    [Fact]
    public void Warranty_return_needs_a_delivered_repair_within_ninety_days_and_charges_no_diagnosis()
    {
        var delivered = OrderAt(OrderStatus.Delivered);
        var deliveredAt = delivered.DeliveredAtUtc!.Value;

        var back = new ServiceOrder(delivered.Customer, new DeviceInfo("Laptop", "Lenovo", "IdeaPad 3"), "Falla otra vez", null,
            5000m, Reception, deliveredAt.AddDays(30), warrantyOf: delivered);
        Assert.Equal(0m, back.DiagnosisFee);

        Assert.Throws<DomainException>(() => new ServiceOrder(delivered.Customer, new DeviceInfo("Laptop", "Lenovo", "IdeaPad 3"),
            "Falla otra vez", null, 5000m, Reception, deliveredAt.AddDays(91), warrantyOf: delivered));
        Assert.Throws<DomainException>(() => new ServiceOrder(delivered.Customer, new DeviceInfo("Laptop", "Lenovo", "IdeaPad 3"),
            "Falla otra vez", null, 5000m, Reception, T0, warrantyOf: OrderAt(OrderStatus.Ready)));
    }

    [Fact]
    public void Public_lookup_closes_thirty_days_after_the_order_closes()
    {
        var open = OrderAt(OrderStatus.InRepair);
        Assert.True(open.IsTrackable(T0.AddYears(1)));

        var delivered = OrderAt(OrderStatus.Delivered);
        Assert.True(delivered.IsTrackable(delivered.UpdatedAtUtc.AddDays(30)));
        Assert.False(delivered.IsTrackable(delivered.UpdatedAtUtc.AddDays(31)));
    }

    [Fact]
    public void Closed_orders_accept_no_more_changes()
    {
        var o = OrderAt(OrderStatus.Delivered);
        Assert.Throws<DomainException>(() => o.Assign("u-other", T0));
        Assert.Throws<DomainException>(() => o.AddPayment(PaymentKind.Final, PaymentMethod.Cash, 100m, Tech, T0));
        Assert.Empty(o.NextStatuses());
    }
}

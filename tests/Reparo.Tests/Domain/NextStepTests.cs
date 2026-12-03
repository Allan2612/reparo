using Reparo.Web.Areas.Taller.Models;
using Reparo.Web.Domain;
using static Reparo.Tests.Domain.ServiceOrderTests;

namespace Reparo.Tests.Domain;

/// <summary>What the order page offers as the next step. The domain enforces the rules; this checks the offer matches them.</summary>
public class NextStepTests
{
    private static NextStep For(ServiceOrder o) => NextStep.For(o, "Laura", null, T0.AddDays(2));

    [Fact]
    public void A_received_order_offers_to_start_diagnosis()
    {
        var step = For(NewOrder());
        Assert.Equal(OrderStatus.Diagnosing, Assert.IsType<MoveTo>(Assert.Single(step.Actions)).To);
    }

    [Fact]
    public void Sending_the_quote_waits_until_there_is_a_diagnosis_and_a_line()
    {
        var o = OrderAt(OrderStatus.Diagnosing);
        Assert.IsType<NotYet>(Assert.Single(For(o).Actions));

        o.SetDiagnosis("Batería agotada", T0);
        o.AddQuoteLine(QuoteLineKind.Part, "Batería", 1, 30000m, T0);
        var send = Assert.IsType<MoveTo>(Assert.Single(For(o).Actions));
        Assert.Equal(OrderStatus.AwaitingApproval, send.To);
        Assert.Contains("33", send.Text); // the total goes on the button
    }

    [Fact]
    public void Waiting_for_the_customer_offers_both_phone_answers_and_confirms_the_rejection()
    {
        var step = For(OrderAt(OrderStatus.AwaitingApproval));

        Assert.Equal(StepTone.Waiting, step.Tone);
        var answers = step.Actions.Cast<AnswerQuote>().ToList();
        Assert.Equal([true, false], answers.Select(a => a.Approve));
        Assert.Null(answers[0].Confirm);
        Assert.NotNull(answers[1].Confirm);
    }

    [Fact]
    public void A_ready_order_with_a_balance_asks_for_payment_before_delivery()
    {
        var step = For(OrderAt(OrderStatus.Ready));

        Assert.Equal(NextStep.PayDialog, Assert.IsType<OpenDialog>(step.Actions[0]).DialogId);
        Assert.IsType<NotYet>(step.Actions[1]);
    }

    [Fact]
    public void A_paid_ready_order_offers_delivery_with_a_confirmation()
    {
        var o = OrderAt(OrderStatus.Ready);
        o.AddPayment(PaymentKind.Final, PaymentMethod.Cash, o.Balance, Tech, T0);

        var deliver = Assert.IsType<MoveTo>(Assert.Single(For(o).Actions));
        Assert.Equal(OrderStatus.Delivered, deliver.To);
        Assert.NotNull(deliver.Confirm);
    }

    [Fact]
    public void Every_status_change_offered_is_one_the_domain_allows()
    {
        var orders = new[] { NewOrder(), OrderAt(OrderStatus.AwaitingApproval), OrderAt(OrderStatus.InRepair), OrderAt(OrderStatus.Ready) };
        foreach (var o in orders)
        {
            o.AddPayment(PaymentKind.Final, PaymentMethod.Cash, Math.Max(o.Balance, 1m), Tech, T0);
            foreach (var move in For(o).Actions.OfType<MoveTo>())
                Assert.Contains(move.To, o.NextStatuses());
        }
    }

    [Fact]
    public void A_closed_order_offers_nothing_or_only_the_warranty_return()
    {
        var returned = OrderAt(OrderStatus.Ready, approve: false);
        returned.AddPayment(PaymentKind.DiagnosisFee, PaymentMethod.Cash, returned.Balance, Tech, T0);
        returned.ChangeStatus(OrderStatus.Delivered, Tech, T0); // returned without repair: no warranty
        Assert.Empty(For(returned).Actions);

        var repaired = OrderAt(OrderStatus.Delivered);
        Assert.IsType<GoTo>(Assert.Single(For(repaired).Actions)); // still under warranty two days later
    }
}

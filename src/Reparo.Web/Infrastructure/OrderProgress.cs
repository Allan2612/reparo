using Reparo.Web.Domain;

namespace Reparo.Web.Infrastructure;

/// <summary>The order's place on the main path (received → delivered), for the progress line on both sides.</summary>
public static class OrderProgress
{
    public sealed record Step(string Label, string State, string? Note);

    private static readonly string[] Names = ["Recibido", "Diagnóstico", "Aprobación", "Reparación", "Listo", "Entregado"];

    private static int IndexOf(OrderStatus status) => status switch
    {
        OrderStatus.Received => 0,
        OrderStatus.Diagnosing => 1,
        OrderStatus.AwaitingApproval => 2,
        OrderStatus.InRepair or OrderStatus.WaitingForParts => 3,
        OrderStatus.Ready => 4,
        OrderStatus.Delivered => 5,
        _ => 0,
    };

    /// <returns>The six steps and whether the order stopped before the end (cancelled or abandoned).</returns>
    public static (IReadOnlyList<Step> Steps, bool Stopped) For(ServiceOrder order)
    {
        var stopped = order.Status is OrderStatus.Cancelled or OrderStatus.Abandoned;
        var before = stopped
            ? order.History.OrderBy(h => h.AtUtc).ThenBy(h => h.Id).LastOrDefault(h => h.To == order.Status)?.From ?? OrderStatus.Received
            : order.Status;
        var current = IndexOf(before);
        var rejected = order.QuoteDecision == QuoteDecision.Rejected;

        var steps = Names.Select((name, i) =>
        {
            var state = order.Status == OrderStatus.Delivered || i < current ? "done" : i == current ? "current" : "upcoming";
            if (i == 3 && rejected) state = "skipped";
            string? note = (i, order.Status) switch
            {
                (2, _) when order.QuoteDecision == QuoteDecision.Approved => "Aprobada",
                (2, _) when rejected => "Rechazada",
                (3, OrderStatus.WaitingForParts) => "Esperando repuestos",
                (3, _) when rejected => "Sin reparar",
                _ when i == current && stopped => Labels.Of(order.Status),
                _ => null,
            };
            return new Step(name, state, note);
        }).ToList();
        return (steps, stopped);
    }

    public static string Initials(string name)
    {
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length switch
        {
            0 => "?",
            1 => parts[0][..1].ToUpperInvariant(),
            _ => (parts[0][..1] + parts[1][..1]).ToUpperInvariant(),
        };
    }
}

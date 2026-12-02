namespace Reparo.Web.Domain;

/// <summary>One line of an order's history: who moved it, from where to where, and when.</summary>
public class StatusChange
{
    public int Id { get; private set; }
    public int ServiceOrderId { get; private set; }

    /// <summary>Null for the first entry, when the order is received.</summary>
    public OrderStatus? From { get; private set; }
    public OrderStatus To { get; private set; }
    public DateTime AtUtc { get; private set; }
    public string By { get; private set; } = "";
    public string? Note { get; private set; }

    private StatusChange() { } // EF Core

    internal StatusChange(OrderStatus? from, OrderStatus to, DateTime atUtc, string by, string? note)
    {
        From = from;
        To = to;
        AtUtc = atUtc;
        By = by;
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
    }
}

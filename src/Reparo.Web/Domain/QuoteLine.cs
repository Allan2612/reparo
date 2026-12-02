namespace Reparo.Web.Domain;

public class QuoteLine
{
    public const int MaxQuantity = 999;

    public int Id { get; private set; }
    public int ServiceOrderId { get; private set; }
    public QuoteLineKind Kind { get; private set; }
    public string Description { get; private set; } = "";
    public int Quantity { get; private set; }

    /// <summary>Colones, before tax.</summary>
    public decimal UnitPrice { get; private set; }

    public decimal LineTotal => Quantity * UnitPrice;

    private QuoteLine() { } // EF Core

    internal QuoteLine(QuoteLineKind kind, string description, int quantity, decimal unitPrice)
    {
        if (string.IsNullOrWhiteSpace(description)) throw new DomainException("La línea necesita una descripción.");
        if (quantity is < 1 or > MaxQuantity) throw new DomainException($"La cantidad debe estar entre 1 y {MaxQuantity}.");
        Money.EnsureValid(unitPrice, "El precio");

        Kind = kind;
        Description = description.Trim();
        Quantity = quantity;
        UnitPrice = unitPrice;
    }
}

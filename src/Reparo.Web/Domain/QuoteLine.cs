namespace Reparo.Web.Domain;

public class QuoteLine
{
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
        if (quantity < 1) throw new DomainException("La cantidad debe ser al menos 1.");
        if (unitPrice < 0) throw new DomainException("El precio no puede ser negativo.");
        if (decimal.Round(unitPrice, 2) != unitPrice) throw new DomainException("El precio admite como máximo 2 decimales.");

        Kind = kind;
        Description = description.Trim();
        Quantity = quantity;
        UnitPrice = unitPrice;
    }
}

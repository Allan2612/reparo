namespace Reparo.Web.Domain;

public class Payment
{
    public int Id { get; private set; }
    public int ServiceOrderId { get; private set; }
    public PaymentKind Kind { get; private set; }
    public PaymentMethod Method { get; private set; }

    /// <summary>Colones, tax included.</summary>
    public decimal Amount { get; private set; }
    public DateTime AtUtc { get; private set; }
    public string ReceivedById { get; private set; } = "";

    private Payment() { } // EF Core

    internal Payment(PaymentKind kind, PaymentMethod method, decimal amount, DateTime atUtc, string receivedById)
    {
        Money.EnsureValid(amount, "El monto");
        if (amount == 0) throw new DomainException("El monto debe ser mayor que cero.");

        Kind = kind;
        Method = method;
        Amount = amount;
        AtUtc = atUtc;
        ReceivedById = receivedById;
    }
}

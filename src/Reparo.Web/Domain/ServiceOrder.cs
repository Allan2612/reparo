namespace Reparo.Web.Domain;

/// <summary>
/// A device left at the shop. Every rule about what can happen to it lives here, so the web layer
/// cannot skip a step: see <see cref="ChangeStatus"/> for the allowed transitions.
/// </summary>
public class ServiceOrder
{
    public const decimal TaxRate = 0.13m; // IVA, Costa Rica

    public int Id { get; private set; }
    public string Code => OrderCode.Format(Id);

    public int CustomerId { get; private set; }
    public Customer Customer { get; private set; } = null!;

    public string DeviceType { get; private set; } = "";
    public string Brand { get; private set; } = "";
    public string Model { get; private set; } = "";
    public string? SerialNumber { get; private set; }
    public string ReportedFault { get; private set; } = "";
    public string? Accessories { get; private set; }
    public string? Diagnosis { get; private set; }

    public OrderStatus Status { get; private set; }
    public QuoteDecision QuoteDecision { get; private set; }
    public string? QuoteDecidedBy { get; private set; }
    public DateTime? QuoteDecidedAtUtc { get; private set; }

    /// <summary>User name of the technician in charge, if any.</summary>
    public string? AssignedTo { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? DeliveredAtUtc { get; private set; }

    /// <summary>Optimistic concurrency token (SQL Server rowversion).</summary>
    public byte[] RowVersion { get; private set; } = [];

    private readonly List<QuoteLine> _quoteLines = [];
    public IReadOnlyCollection<QuoteLine> QuoteLines => _quoteLines;

    private readonly List<StatusChange> _history = [];
    public IReadOnlyCollection<StatusChange> History => _history;

    public decimal Subtotal => _quoteLines.Sum(l => l.LineTotal);
    public decimal Tax => decimal.Round(Subtotal * TaxRate, 2, MidpointRounding.AwayFromZero);
    public decimal Total => Subtotal + Tax;

    private ServiceOrder() { } // EF Core

    public ServiceOrder(Customer customer, DeviceInfo device, string reportedFault, string? accessories, string by, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(customer);
        if (string.IsNullOrWhiteSpace(reportedFault)) throw new DomainException("Describa la falla que reporta el cliente.");

        Customer = customer;
        SetDevice(device);
        ReportedFault = reportedFault.Trim();
        Accessories = Clean(accessories);
        Status = OrderStatus.Received;
        CreatedAtUtc = nowUtc;
        _history.Add(new StatusChange(null, OrderStatus.Received, nowUtc, by, null));
    }

    public void SetDevice(DeviceInfo device)
    {
        if (string.IsNullOrWhiteSpace(device.Type)) throw new DomainException("Indique el tipo de equipo.");
        if (string.IsNullOrWhiteSpace(device.Brand)) throw new DomainException("Indique la marca.");
        if (string.IsNullOrWhiteSpace(device.Model)) throw new DomainException("Indique el modelo.");

        DeviceType = device.Type.Trim();
        Brand = device.Brand.Trim();
        Model = device.Model.Trim();
        SerialNumber = Clean(device.SerialNumber);
    }

    public void Assign(string? userName) => AssignedTo = Clean(userName);

    public void SetDiagnosis(string? diagnosis)
    {
        if (Status is not (OrderStatus.Received or OrderStatus.Diagnosing))
            throw new DomainException("El diagnóstico ya no se puede cambiar: la cotización se envió al cliente.");
        Diagnosis = Clean(diagnosis);
    }

    public QuoteLine AddQuoteLine(QuoteLineKind kind, string description, int quantity, decimal unitPrice)
    {
        EnsureQuoteEditable();
        var line = new QuoteLine(kind, description, quantity, unitPrice);
        _quoteLines.Add(line);
        return line;
    }

    public void RemoveQuoteLine(QuoteLine line)
    {
        EnsureQuoteEditable();
        if (!_quoteLines.Remove(line)) throw new DomainException("Esa línea no pertenece a esta orden.");
    }

    /// <summary>The customer's answer to the quote, given on the public page or by phone to the staff.</summary>
    public void DecideQuote(bool approve, string by, DateTime nowUtc)
    {
        if (Status != OrderStatus.AwaitingApproval)
            throw new DomainException("La orden no está esperando aprobación.");
        if (QuoteDecision != QuoteDecision.Pending)
            throw new DomainException("La cotización ya fue respondida.");

        QuoteDecision = approve ? QuoteDecision.Approved : QuoteDecision.Rejected;
        QuoteDecidedBy = by;
        QuoteDecidedAtUtc = nowUtc;
    }

    /// <summary>The statuses this order can move to right now.</summary>
    public IReadOnlyList<OrderStatus> NextStatuses() => Status switch
    {
        OrderStatus.Received => [OrderStatus.Diagnosing],
        OrderStatus.Diagnosing => [OrderStatus.AwaitingApproval],
        OrderStatus.AwaitingApproval => QuoteDecision switch
        {
            QuoteDecision.Approved => [OrderStatus.InRepair],
            QuoteDecision.Rejected => [OrderStatus.Ready],
            _ => [],
        },
        OrderStatus.InRepair => [OrderStatus.Ready],
        OrderStatus.Ready => [OrderStatus.Delivered],
        _ => [],
    };

    public void ChangeStatus(OrderStatus to, string by, DateTime nowUtc, string? note = null)
    {
        if (to == OrderStatus.AwaitingApproval && Status == OrderStatus.Diagnosing)
        {
            if (string.IsNullOrWhiteSpace(Diagnosis)) throw new DomainException("Escriba el diagnóstico antes de enviar la cotización.");
            if (_quoteLines.Count == 0) throw new DomainException("La cotización necesita al menos una línea.");
        }
        if (Status == OrderStatus.AwaitingApproval && QuoteDecision == QuoteDecision.Pending)
            throw new DomainException("Falta la respuesta del cliente a la cotización.");
        if (!NextStatuses().Contains(to))
            throw new DomainException($"No se puede pasar de «{Labels.Of(Status)}» a «{Labels.Of(to)}».");

        _history.Add(new StatusChange(Status, to, nowUtc, by, note));
        Status = to;
        if (to == OrderStatus.Delivered) DeliveredAtUtc = nowUtc;
    }

    private void EnsureQuoteEditable()
    {
        if (Status != OrderStatus.Diagnosing)
            throw new DomainException("La cotización solo se puede editar durante el diagnóstico.");
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

public readonly record struct DeviceInfo(string Type, string Brand, string Model, string? SerialNumber = null);

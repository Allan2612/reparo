namespace Reparo.Web.Domain;

/// <summary>
/// A device left at the shop. Every rule about what can happen to it lives here, so the web layer
/// cannot skip a step. Every change sets <see cref="UpdatedAtUtc"/>, so saving always updates the
/// order row and its RowVersion is checked, even when only a quote line or a payment changed.
/// </summary>
public class ServiceOrder
{
    public const decimal CurrentTaxRate = 0.13m; // IVA, Costa Rica
    public const int RepairWarrantyDays = 90;
    public static readonly TimeSpan AbandonAfter = TimeSpan.FromDays(90);
    public static readonly TimeSpan TrackingClosesAfter = TimeSpan.FromDays(30);

    /// <summary>The statuses that end an order. The one place this rule lives (SQL in migrations and raw queries repeats it by name).</summary>
    public static readonly OrderStatus[] ClosedStatuses = [OrderStatus.Delivered, OrderStatus.Cancelled, OrderStatus.Abandoned];

    public static bool IsClosedStatus(OrderStatus status) => Array.IndexOf(ClosedStatuses, status) >= 0;

    private static readonly Dictionary<OrderStatus, OrderStatus[]> Transitions = new()
    {
        [OrderStatus.Received] = [OrderStatus.Diagnosing, OrderStatus.Cancelled],
        [OrderStatus.Diagnosing] = [OrderStatus.AwaitingApproval, OrderStatus.Cancelled],
        [OrderStatus.AwaitingApproval] = [OrderStatus.InRepair, OrderStatus.Ready, OrderStatus.Cancelled],
        [OrderStatus.InRepair] = [OrderStatus.WaitingForParts, OrderStatus.Ready],
        [OrderStatus.WaitingForParts] = [OrderStatus.InRepair],
        [OrderStatus.Ready] = [OrderStatus.Delivered, OrderStatus.Abandoned],
    };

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

    /// <summary>When the order entered its current status. Stored, so rules about time in a status do not depend on the history being loaded.</summary>
    public DateTime StatusChangedAtUtc { get; private set; }

    /// <summary>Charged when the quote is rejected or the order is cancelled after diagnosis. Tax included.</summary>
    public decimal DiagnosisFee { get; private set; }

    /// <summary>True once the device went into diagnosis; from then on the diagnosis fee is owed.</summary>
    public bool DiagnosisStarted { get; private set; }

    /// <summary>Tax rate when the order was received, so old quotes keep their totals if the rate changes.</summary>
    public decimal TaxRate { get; private set; }

    public QuoteDecision QuoteDecision { get; private set; }
    public DecisionChannel? QuoteDecisionChannel { get; private set; }

    /// <summary>Staff member who recorded a phone answer; null when the customer answered on the web.</summary>
    public string? QuoteDecidedById { get; private set; }
    public DateTime? QuoteDecidedAtUtc { get; private set; }

    public string? AssignedToId { get; private set; }

    /// <summary>Set on delivery: 90 days for a repair, 0 when returned without repair.</summary>
    public int? WarrantyDays { get; private set; }

    /// <summary>For a warranty return, the order it comes back under.</summary>
    public int? ParentOrderId { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    public DateTime? DeliveredAtUtc { get; private set; }

    /// <summary>Optimistic concurrency token (SQL Server rowversion).</summary>
    public byte[] RowVersion { get; private set; } = [];

    public TrackingAccess? Tracking { get; private set; }

    private readonly List<QuoteLine> _quoteLines = [];
    public IReadOnlyCollection<QuoteLine> QuoteLines => _quoteLines;

    private readonly List<StatusChange> _history = [];
    public IReadOnlyCollection<StatusChange> History => _history;

    private readonly List<Payment> _payments = [];
    public IReadOnlyCollection<Payment> Payments => _payments;

    public decimal Subtotal => _quoteLines.Sum(l => l.LineTotal);
    public decimal Tax => decimal.Round(Subtotal * TaxRate, 2, MidpointRounding.AwayFromZero);
    public decimal Total => Subtotal + Tax;

    /// <summary>What the customer owes: the quote if approved, otherwise the diagnosis fee once diagnosis started.</summary>
    public decimal AmountDue => QuoteDecision == QuoteDecision.Approved ? Total : DiagnosisStarted ? DiagnosisFee : 0m;
    public decimal Paid => _payments.Sum(p => p.Amount);
    public decimal Balance => AmountDue - Paid;

    public bool IsClosed => IsClosedStatus(Status);

    private ServiceOrder() { } // EF Core

    /// <param name="warrantyOf">The delivered order this one returns under warranty, if any (no diagnosis fee).</param>
    public ServiceOrder(Customer customer, DeviceInfo device, string reportedFault, string? accessories,
        decimal diagnosisFee, Actor by, DateTime nowUtc, ServiceOrder? warrantyOf = null)
    {
        ArgumentNullException.ThrowIfNull(customer);
        if (string.IsNullOrWhiteSpace(reportedFault)) throw new DomainException("Describa la falla que reporta el cliente.");
        Money.EnsureValid(diagnosisFee, "El cargo de diagnóstico");

        if (warrantyOf is not null)
        {
            if (!warrantyOf.IsUnderWarranty(nowUtc))
                throw new DomainException($"La orden {warrantyOf.Code} no está en garantía.");
            ParentOrderId = warrantyOf.Id;
            diagnosisFee = 0m;
        }

        Customer = customer;
        SetDevice(device);
        ReportedFault = reportedFault.Trim();
        Accessories = Clean(accessories);
        DiagnosisFee = diagnosisFee;
        TaxRate = CurrentTaxRate;
        Status = OrderStatus.Received;
        StatusChangedAtUtc = nowUtc;
        CreatedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
        _history.Add(new StatusChange(null, OrderStatus.Received, nowUtc, by, null));
    }

    public bool IsUnderWarranty(DateTime nowUtc) =>
        Status == OrderStatus.Delivered && DeliveredAtUtc is { } at && WarrantyDays > 0 && nowUtc <= at.AddDays(WarrantyDays.Value);

    /// <summary>The public lookup closes 30 days after the order is closed.</summary>
    public bool IsTrackable(DateTime nowUtc) => !IsClosed || nowUtc <= UpdatedAtUtc + TrackingClosesAfter;

    /// <summary>Creates or replaces the lookup PIN. Returns it in plain text, to print once.</summary>
    public string IssueTrackingPin()
    {
        Tracking ??= new TrackingAccess();
        return Tracking.Reissue();
    }

    public void SetDevice(DeviceInfo device)
    {
        if (string.IsNullOrWhiteSpace(device.Type)) throw new DomainException("Indique el tipo de equipo.");
        if (string.IsNullOrWhiteSpace(device.Brand)) throw new DomainException("Indique la marca.");
        if (string.IsNullOrWhiteSpace(device.Model)) throw new DomainException("Indique el modelo.");

        DeviceType = device.Type.Trim();
        Brand = device.Brand.Trim();
        Model = device.Model.Trim();
        SerialNumber = Clean(device.SerialNumber)?.ToUpperInvariant();
    }

    public void Assign(string? userId, DateTime nowUtc)
    {
        EnsureOpen();
        AssignedToId = Clean(userId);
        Touch(nowUtc);
    }

    public void SetDiagnosis(string? diagnosis, DateTime nowUtc)
    {
        if (Status != OrderStatus.Diagnosing)
            throw new DomainException("El diagnóstico solo se escribe mientras la orden está en diagnóstico.");
        Diagnosis = Clean(diagnosis);
        Touch(nowUtc);
    }

    public QuoteLine AddQuoteLine(QuoteLineKind kind, string description, int quantity, decimal unitPrice, DateTime nowUtc)
    {
        EnsureQuoteEditable();
        var line = new QuoteLine(kind, description, quantity, unitPrice);
        _quoteLines.Add(line);
        Touch(nowUtc);
        return line;
    }

    public void RemoveQuoteLine(int lineId, DateTime nowUtc)
    {
        EnsureQuoteEditable();
        var line = _quoteLines.Find(l => l.Id == lineId) ?? throw new DomainException("Esa línea no pertenece a esta orden.");
        _quoteLines.Remove(line);
        Touch(nowUtc);
    }

    /// <summary>The customer's answer to the quote: on the public page (no staff) or by phone (recorded by staff).</summary>
    public void DecideQuote(bool approve, DecisionChannel channel, string? staffUserId, DateTime nowUtc)
    {
        if (Status != OrderStatus.AwaitingApproval)
            throw new DomainException("La orden no está esperando aprobación.");
        if (QuoteDecision != QuoteDecision.Pending)
            throw new DomainException("La cotización ya fue respondida.");
        if (channel == DecisionChannel.Phone && string.IsNullOrWhiteSpace(staffUserId))
            throw new DomainException("Una respuesta por teléfono la registra alguien del taller.");

        QuoteDecision = approve ? QuoteDecision.Approved : QuoteDecision.Rejected;
        QuoteDecisionChannel = channel;
        QuoteDecidedById = channel == DecisionChannel.Phone ? staffUserId : null;
        QuoteDecidedAtUtc = nowUtc;
        Touch(nowUtc);
    }

    public Payment AddPayment(PaymentKind kind, PaymentMethod method, decimal amount, Actor by, DateTime nowUtc)
    {
        if (Status is OrderStatus.Delivered or OrderStatus.Abandoned)
            throw new DomainException("La orden ya está cerrada.");
        var payment = new Payment(kind, method, amount, nowUtc, by.UserId);
        _payments.Add(payment);
        Touch(nowUtc);
        return payment;
    }

    /// <summary>The statuses this order can move to right now, before checking notes and payments.</summary>
    public IReadOnlyList<OrderStatus> NextStatuses()
    {
        if (!Transitions.TryGetValue(Status, out var next)) return [];
        if (Status != OrderStatus.AwaitingApproval) return next;
        return QuoteDecision switch
        {
            QuoteDecision.Approved => [OrderStatus.InRepair, OrderStatus.Cancelled],
            QuoteDecision.Rejected => [OrderStatus.Ready],
            _ => [OrderStatus.Cancelled],
        };
    }

    public void ChangeStatus(OrderStatus to, Actor by, DateTime nowUtc, string? note = null)
    {
        if (!NextStatuses().Contains(to))
        {
            if (Status == OrderStatus.AwaitingApproval && QuoteDecision == QuoteDecision.Pending)
                throw new DomainException("Falta la respuesta del cliente a la cotización.");
            throw new DomainException($"No se puede pasar de «{Labels.Of(Status)}» a «{Labels.Of(to)}».");
        }

        switch (to)
        {
            case OrderStatus.AwaitingApproval when string.IsNullOrWhiteSpace(Diagnosis):
                throw new DomainException("Escriba el diagnóstico antes de enviar la cotización.");
            case OrderStatus.AwaitingApproval when _quoteLines.Count == 0:
                throw new DomainException("La cotización necesita al menos una línea.");
            case OrderStatus.WaitingForParts or OrderStatus.Cancelled when string.IsNullOrWhiteSpace(note):
                throw new DomainException("Indique el motivo en la nota.");
            case OrderStatus.Delivered when Balance > 0:
                throw new DomainException($"Hay un saldo pendiente de ₡{Balance:N2}.");
            case OrderStatus.Abandoned when nowUtc - StatusChangedAtUtc < AbandonAfter:
                throw new DomainException("Solo se marca como abandonado después de 90 días listo para retirar.");
        }

        _history.Add(new StatusChange(Status, to, nowUtc, by, note));
        Status = to;
        StatusChangedAtUtc = nowUtc;
        if (to == OrderStatus.Diagnosing) DiagnosisStarted = true;
        if (to == OrderStatus.Delivered)
        {
            DeliveredAtUtc = nowUtc;
            WarrantyDays = QuoteDecision == QuoteDecision.Approved ? RepairWarrantyDays : 0;
        }
        Touch(nowUtc);
    }

    private void EnsureQuoteEditable()
    {
        if (Status != OrderStatus.Diagnosing)
            throw new DomainException("La cotización solo se puede editar durante el diagnóstico.");
    }

    private void EnsureOpen()
    {
        if (IsClosed) throw new DomainException("La orden ya está cerrada.");
    }

    // Always a new value, even for two changes at the same instant: an unchanged value would not be saved,
    // and then the RowVersion check would be skipped.
    private void Touch(DateTime nowUtc) => UpdatedAtUtc = nowUtc > UpdatedAtUtc ? nowUtc : UpdatedAtUtc.AddTicks(1);

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

public readonly record struct DeviceInfo(string Type, string Brand, string Model, string? SerialNumber = null);

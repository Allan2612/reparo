using System.ComponentModel.DataAnnotations;
using Reparo.Web.Domain;

namespace Reparo.Web.Areas.Taller.Models;

public sealed record OrderRow(
    int Id, string CustomerName, int CustomerId, string Device, OrderStatus Status,
    string? Technician, DateTime CreatedAtUtc, DateTime InStatusSinceUtc)
{
    public string Code => OrderCode.Format(Id);
}

public sealed class OrderListFilter
{
    public string? Q { get; set; }
    public List<OrderStatus> Estado { get; set; } = [];
    public bool Mias { get; set; }
    public bool Abiertas { get; set; }
    public int Pagina { get; set; } = 1;
}

public sealed record OrderListPage(OrderListFilter Filter, IReadOnlyList<OrderRow> Rows, int Page, int Total, int PageSize,
    IReadOnlyDictionary<OrderStatus, int> Counts)
{
    public int OpenCount => Counts.Where(c => !ServiceOrder.IsClosedStatus(c.Key)).Sum(c => c.Value);

    public int Pages => Math.Max(1, (int)Math.Ceiling(Total / (double)PageSize));
}

public sealed class NewOrderInput
{
    [Required(ErrorMessage = "Escriba el teléfono del cliente.")]
    [RegularExpression(@"^[\d\s\-+()]{8,20}$", ErrorMessage = "Escriba un teléfono de al menos 8 dígitos.")]
    [Display(Name = "Teléfono")]
    public string Phone { get; set; } = "";

    [Required(ErrorMessage = "Escriba el nombre del cliente.")]
    [StringLength(120)]
    [Display(Name = "Nombre del cliente")]
    public string CustomerName { get; set; } = "";

    [EmailAddress(ErrorMessage = "Ese correo no es válido.")]
    [StringLength(254)]
    [Display(Name = "Correo (opcional)")]
    public string? Email { get; set; }

    [Required(ErrorMessage = "Indique el tipo de equipo.")]
    [StringLength(60)]
    [Display(Name = "Tipo de equipo")]
    public string DeviceType { get; set; } = "";

    [Required(ErrorMessage = "Indique la marca.")]
    [StringLength(60)]
    [Display(Name = "Marca")]
    public string Brand { get; set; } = "";

    [Required(ErrorMessage = "Indique el modelo.")]
    [StringLength(80)]
    [Display(Name = "Modelo")]
    public string Model { get; set; } = "";

    [StringLength(80)]
    [Display(Name = "Número de serie")]
    public string? SerialNumber { get; set; }

    [Required(ErrorMessage = "Describa la falla.")]
    [StringLength(1000)]
    [Display(Name = "Falla que reporta el cliente")]
    public string ReportedFault { get; set; } = "";

    [StringLength(300)]
    [Display(Name = "Accesorios que deja")]
    public string? Accessories { get; set; }

    [Range(0, 1_000_000, ErrorMessage = "El cargo de diagnóstico debe estar entre 0 y 1 000 000.")]
    [Display(Name = "Cargo de diagnóstico (₡, IVA incluido)")]
    public decimal DiagnosisFee { get; set; } = 5000m;

    [StringLength(12)]
    [Display(Name = "Reingreso por garantía de la orden")]
    public string? WarrantyOfCode { get; set; }
}

public sealed record HistoryRow(OrderStatus? From, OrderStatus To, DateTime AtUtc, string ByName, string? Note);

public sealed record PaymentRow(PaymentKind Kind, PaymentMethod Method, decimal Amount, DateTime AtUtc, string ReceivedBy);

public sealed record StaffOption(string Id, string FullName);

public sealed class OrderDetails
{
    public required ServiceOrder Order { get; init; }
    public required IReadOnlyList<HistoryRow> History { get; init; }
    public required IReadOnlyList<PaymentRow> Payments { get; init; }
    public required IReadOnlyList<StaffOption> Technicians { get; init; }
    public required NextStep NextStep { get; init; }
    public required DateTime NowUtc { get; init; }
    public string? AssignedName { get; init; }
    public string? DecidedByName { get; init; }

    /// <summary>Another delivered order with the same serial number, delivered in the last 90 days (EXISTS).</summary>
    public int? RecentRepairOfSameSerial { get; init; }

    public IReadOnlyList<Queries.WarrantyChainQuery.ChainRow> WarrantyChain { get; init; } = [];
    public string? WarrantyChainSql { get; init; }

    public string RowVersion => Convert.ToBase64String(Order.RowVersion);
}

public sealed class QuoteLineInput
{
    public QuoteLineKind Kind { get; set; }

    [Required(ErrorMessage = "Escriba la descripción.")]
    [StringLength(200)]
    public string Description { get; set; } = "";

    [Range(1, QuoteLine.MaxQuantity, ErrorMessage = "La cantidad va de 1 a 999.")]
    public int Quantity { get; set; } = 1;

    [Range(0, 100_000_000, ErrorMessage = "Escriba un precio válido.")]
    public decimal UnitPrice { get; set; }
}

public sealed class PaymentInput
{
    public PaymentKind Kind { get; set; }
    public PaymentMethod Method { get; set; }

    [Range(0.01, 100_000_000, ErrorMessage = "Escriba un monto válido.")]
    public decimal Amount { get; set; }
}

/// <summary>A one-button form that moves an order to another status (see Views/Shared/_StatusButton.cshtml).</summary>
public sealed record StatusButton(int Id, string RowVersion, OrderStatus To, string Text, string Css = "btn-primary",
    string Icon = "arrow-right", string? Confirm = null);

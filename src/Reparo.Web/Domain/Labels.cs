namespace Reparo.Web.Domain;

/// <summary>Spanish names shown to people for the domain enums. The OrderStatuses table is seeded from here.</summary>
public static class Labels
{
    public static string Of(OrderStatus status) => status switch
    {
        OrderStatus.Received => "Recibido",
        OrderStatus.Diagnosing => "En diagnóstico",
        OrderStatus.AwaitingApproval => "Esperando aprobación",
        OrderStatus.InRepair => "En reparación",
        OrderStatus.WaitingForParts => "Esperando repuestos",
        OrderStatus.Ready => "Listo para retirar",
        OrderStatus.Delivered => "Entregado",
        OrderStatus.Cancelled => "Cancelada",
        OrderStatus.Abandoned => "Abandonado",
        _ => status.ToString(),
    };

    public static string Of(QuoteDecision decision) => decision switch
    {
        QuoteDecision.Pending => "Pendiente",
        QuoteDecision.Approved => "Aprobada",
        QuoteDecision.Rejected => "Rechazada",
        _ => decision.ToString(),
    };

    public static string Of(DecisionChannel channel) => channel switch
    {
        DecisionChannel.Web => "Consulta web",
        DecisionChannel.Phone => "Teléfono",
        _ => channel.ToString(),
    };

    public static string Of(QuoteLineKind kind) => kind switch
    {
        QuoteLineKind.Part => "Repuesto",
        QuoteLineKind.Labor => "Mano de obra",
        _ => kind.ToString(),
    };

    public static string Of(PaymentKind kind) => kind switch
    {
        PaymentKind.Deposit => "Adelanto",
        PaymentKind.DiagnosisFee => "Diagnóstico",
        PaymentKind.Final => "Pago final",
        _ => kind.ToString(),
    };

    public static string Of(PaymentMethod method) => method switch
    {
        PaymentMethod.Cash => "Efectivo",
        PaymentMethod.Card => "Tarjeta",
        PaymentMethod.Sinpe => "SINPE Móvil",
        _ => method.ToString(),
    };
}

namespace Reparo.Web.Domain;

/// <summary>Spanish names shown to people for the domain enums.</summary>
public static class Labels
{
    public static string Of(OrderStatus status) => status switch
    {
        OrderStatus.Received => "Recibido",
        OrderStatus.Diagnosing => "En diagnóstico",
        OrderStatus.AwaitingApproval => "Esperando aprobación",
        OrderStatus.InRepair => "En reparación",
        OrderStatus.Ready => "Listo para retirar",
        OrderStatus.Delivered => "Entregado",
        _ => status.ToString(),
    };

    public static string Of(QuoteDecision decision) => decision switch
    {
        QuoteDecision.Pending => "Pendiente",
        QuoteDecision.Approved => "Aprobada",
        QuoteDecision.Rejected => "Rechazada",
        _ => decision.ToString(),
    };

    public static string Of(QuoteLineKind kind) => kind switch
    {
        QuoteLineKind.Part => "Repuesto",
        QuoteLineKind.Labor => "Mano de obra",
        _ => kind.ToString(),
    };
}

using Reparo.Web.Domain;
using Reparo.Web.Infrastructure;

namespace Reparo.Web.Areas.Taller.Models;

public enum StepTone
{
    Normal,
    Waiting,
    Closed,
    Stopped,
}

/// <summary>A button in the "next step" panel. The view draws each kind; the decision of which ones appear is here.</summary>
public abstract record StepAction(string Text, string Icon, bool Primary);

/// <summary>Moves the order to another status.</summary>
public sealed record MoveTo(OrderStatus To, string Text, string Icon, bool Primary = true, string? Confirm = null) : StepAction(Text, Icon, Primary);

/// <summary>Records the customer's answer given by phone.</summary>
public sealed record AnswerQuote(bool Approve, string Text, string Icon, bool Primary, string? Confirm = null) : StepAction(Text, Icon, Primary);

/// <summary>Opens one of the order page's dialogs (cancel, parts, payment).</summary>
public sealed record OpenDialog(string DialogId, string Text, string Icon, bool Primary) : StepAction(Text, Icon, Primary);

/// <summary>Goes to another page.</summary>
public sealed record GoTo(string Href, string Text, string Icon) : StepAction(Text, Icon, Primary: false);

/// <summary>Shown but disabled, so the person sees what comes after the current task.</summary>
public sealed record NotYet(string Text) : StepAction(Text, "", Primary: false);

/// <summary>
/// The one thing to do next with an order, by status: what to tell the person and which buttons to offer.
/// The domain still enforces every rule; this only chooses what to show.
/// </summary>
public sealed record NextStep(StepTone Tone, string Icon, string Title, string Text, IReadOnlyList<StepAction> Actions)
{
    public const string PartsDialog = "dlg-parts";
    public const string PayDialog = "dlg-pay";

    public static NextStep For(ServiceOrder o, string? decidedByName, string? lastNote, DateTime nowUtc) => o.Status switch
    {
        OrderStatus.Received => new(StepTone.Normal, "play", "Empezar el diagnóstico",
            "Revise el equipo y escriba qué tiene. Desde ese momento se cobra el diagnóstico si no se aprueba la reparación.",
            [new MoveTo(OrderStatus.Diagnosing, "Empezar diagnóstico", "play")]),

        OrderStatus.Diagnosing when string.IsNullOrWhiteSpace(o.Diagnosis) || o.QuoteLines.Count == 0 => new(StepTone.Normal, "note-pencil",
            "Diagnóstico y cotización", "Escriba el diagnóstico y agregue al menos una línea a la cotización.",
            [new NotYet("Enviar cotización")]),

        OrderStatus.Diagnosing => new(StepTone.Normal, "note-pencil", "Diagnóstico y cotización",
            "Todo listo: envíe la cotización para que el cliente la apruebe.",
            [new MoveTo(OrderStatus.AwaitingApproval, $"Enviar cotización ({o.Total.Colones()})", "arrow-right")]),

        OrderStatus.AwaitingApproval when o.QuoteDecision == QuoteDecision.Pending => new(StepTone.Waiting, "hourglass-medium",
            "Esperando la respuesta del cliente",
            "Puede responder desde la consulta web con su PIN. Si llama, registre aquí lo que dijo.",
            [
                new AnswerQuote(true, "Aprobó por teléfono", "phone", Primary: true),
                new AnswerQuote(false, "Rechazó", "x", Primary: false,
                    "Se registrará que el cliente rechazó la reparación por teléfono. El equipo se devuelve sin reparar y se cobra el diagnóstico."),
            ]),

        OrderStatus.AwaitingApproval when o.QuoteDecision == QuoteDecision.Approved => new(StepTone.Normal, "check-circle",
            "El cliente aprobó la reparación",
            $"{(o.QuoteDecisionChannel == DecisionChannel.Phone ? $"Por teléfono (registró {decidedByName})" : "Desde la consulta web")} · {o.QuoteDecidedAtUtc.Short()}",
            [new MoveTo(OrderStatus.InRepair, "Empezar reparación", "wrench")]),

        OrderStatus.AwaitingApproval => new(StepTone.Closed, "x-circle", "El cliente rechazó la reparación",
            $"Deje el equipo listo para retirar. Se cobra el diagnóstico ({o.DiagnosisFee.Colones()}).",
            [new MoveTo(OrderStatus.Ready, "Listo para retirar (sin reparar)", "storefront")]),

        OrderStatus.InRepair => new(StepTone.Normal, "wrench", "En reparación",
            "Cuando termine, márquelo listo para que el cliente lo vea en la consulta.",
            [new OpenDialog(PartsDialog, "Esperando repuestos", "package", Primary: false), new MoveTo(OrderStatus.Ready, "Listo para retirar", "check")]),

        OrderStatus.WaitingForParts => new(StepTone.Waiting, "package", "Esperando repuestos",
            lastNote ?? "Cuando llegue el repuesto, siga con la reparación.",
            [new MoveTo(OrderStatus.InRepair, "Llegó el repuesto", "wrench")]),

        OrderStatus.Ready when o.Balance > 0 => new(StepTone.Normal, "hand-coins", $"Cobrar {o.Balance.Colones()} y entregar",
            "Registre el pago; después se habilita la entrega.",
            [new OpenDialog(PayDialog, "Registrar pago", "currency-circle-dollar", Primary: true), new NotYet("Entregar")]),

        OrderStatus.Ready => new(StepTone.Normal, "storefront", "Listo para retirar",
            "Pagado por completo. Entréguelo cuando venga el cliente con su comprobante.",
            [new MoveTo(OrderStatus.Delivered, "Entregar al cliente", "check", Confirm: "Se registrará la entrega y empieza a correr la garantía.")]),

        OrderStatus.Delivered => new(StepTone.Closed, "check-circle", $"Entregado el {o.DeliveredAtUtc.Short()}",
            o.WarrantyDays > 0
                ? $"Garantía de {o.WarrantyDays} días, hasta el {o.DeliveredAtUtc!.Value.AddDays(o.WarrantyDays.Value).Day()}."
                : "Se devolvió sin reparar: no tiene garantía.",
            o.IsUnderWarranty(nowUtc)
                ? [new GoTo($"/taller/ordenes/nueva?telefono={o.Customer.Phone}&garantia={o.Code}", "Recibir por garantía", "shield-check")]
                : []),

        _ => new(StepTone.Stopped, "x-circle", Labels.Of(o.Status), lastNote ?? "La orden está cerrada.", []),
    };
}

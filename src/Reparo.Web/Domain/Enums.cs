namespace Reparo.Web.Domain;

public enum OrderStatus
{
    Received,
    Diagnosing,
    AwaitingApproval,
    InRepair,
    Ready,
    Delivered,
}

public enum QuoteDecision
{
    Pending,
    Approved,
    Rejected,
}

public enum QuoteLineKind
{
    Part,
    Labor,
}

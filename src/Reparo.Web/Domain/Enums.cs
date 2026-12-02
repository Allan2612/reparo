namespace Reparo.Web.Domain;

public enum OrderStatus
{
    Received,
    Diagnosing,
    AwaitingApproval,
    InRepair,
    WaitingForParts,
    Ready,
    Delivered,
    Cancelled,
    Abandoned,
}

public enum QuoteDecision
{
    Pending,
    Approved,
    Rejected,
}

/// <summary>Where the customer's answer to the quote came from.</summary>
public enum DecisionChannel
{
    Web,
    Phone,
}

public enum QuoteLineKind
{
    Part,
    Labor,
}

public enum PaymentKind
{
    Deposit,
    DiagnosisFee,
    Final,
}

public enum PaymentMethod
{
    Cash,
    Card,
    Sinpe,
}

/// <summary>A staff member acting on an order: user id (foreign key) and display name at that moment.</summary>
public readonly record struct Actor(string UserId, string Name);

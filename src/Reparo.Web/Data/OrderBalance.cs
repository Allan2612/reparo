namespace Reparo.Web.Data;

/// <summary>
/// A row of the SQL view v_OrderBalances (created in a migration): what each order owes, what was paid and
/// the balance, computed in the database with the same rules as ServiceOrder.AmountDue. Read-only.
/// </summary>
public class OrderBalance
{
    public int ServiceOrderId { get; set; }
    public decimal AmountDue { get; set; }
    public decimal Paid { get; set; }
    public decimal Balance { get; set; }
}

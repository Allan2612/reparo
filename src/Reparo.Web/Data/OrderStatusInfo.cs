using Reparo.Web.Domain;

namespace Reparo.Web.Data;

/// <summary>
/// Lookup row for each <see cref="OrderStatus"/>, seeded from the enum. ServiceOrders.Status is a foreign
/// key to it, so the database rejects unknown statuses, and reports can list every status (RIGHT JOIN).
/// </summary>
public class OrderStatusInfo
{
    public OrderStatus Code { get; set; }
    public string Name { get; set; } = "";
    public int SortOrder { get; set; }
    public bool IsOpen { get; set; }

    public static IEnumerable<OrderStatusInfo> All() =>
        Enum.GetValues<OrderStatus>().Select((s, i) => new OrderStatusInfo
        {
            Code = s,
            Name = Labels.Of(s),
            SortOrder = i + 1,
            IsOpen = s is not (OrderStatus.Delivered or OrderStatus.Cancelled or OrderStatus.Abandoned),
        });
}

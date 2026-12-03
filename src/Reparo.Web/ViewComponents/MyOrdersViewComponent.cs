using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Reparo.Web.Data;
using Reparo.Web.Domain;

namespace Reparo.Web.ViewComponents;

/// <summary>Menu link to the signed-in technician's open orders, with how many there are.</summary>
public sealed class MyOrdersViewComponent(ReparoDbContext db) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync(bool current)
    {
        var userId = UserClaimsPrincipal.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        var count = userId is null ? 0 : await db.ServiceOrders.CountAsync(o =>
            o.AssignedToId == userId
            && o.Status != OrderStatus.Delivered && o.Status != OrderStatus.Cancelled && o.Status != OrderStatus.Abandoned);
        return View((count, current));
    }
}

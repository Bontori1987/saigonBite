using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using SaigonBite.Web.Services.Delivery;

namespace SaigonBite.Web.Controllers.Admin;

public sealed record AdminDeliveriesVm(List<DeliveryRow> Rows, List<AppUser> Shippers, int? HubId, string? ShipperId, OrderStatus? Status);

[Authorize(Roles = Roles.Admin)]
public class AdminDeliveriesController(IDeliveryService deliveries, IOrderTransitionService transitions, UserManager<AppUser> users,
                                       IStringLocalizer<SharedResource> loc) : Controller
{
    public async Task<IActionResult> Index(int? hubId, string? shipperId, OrderStatus? status) =>                    // FR48
        View(new AdminDeliveriesVm(await deliveries.HistoryAsync(hubId, shipperId, status),
                                   (await users.GetUsersInRoleAsync(Roles.Shipper)).Where(u => u.IsActive).ToList(), hubId, shipperId, status));

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Assign(int orderId, string shipperId)                                           // FR43
    {
        var t = await deliveries.AssignAsync(orderId, shipperId);
        if (!t.Ok) TempData["Error"] = loc[t.ErrorKey ?? "Err.OrderUpdated"].Value;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int orderId, string? reason)                                             // FR42: Confirmed only, reason required
    {
        if (string.IsNullOrWhiteSpace(reason)) { TempData["Error"] = loc["Err.ReasonRequired"].Value; return RedirectToAction(nameof(Index)); }
        var t = await transitions.ChangeStatusAsync(orderId, OrderStatus.Cancelled, Roles.Admin, users.GetUserId(User)!, reason.Trim());
        if (!t.Ok) TempData["Error"] = loc[t.ErrorKey ?? "Err.InvalidTransition"].Value;
        return RedirectToAction(nameof(Index));
    }
}

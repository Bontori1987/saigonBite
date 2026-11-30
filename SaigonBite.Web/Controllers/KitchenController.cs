using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using SaigonBite.Web.Services.Delivery;

namespace SaigonBite.Web.Controllers;

[Authorize(Roles = Roles.KitchenStaff)]
public class KitchenController(IDeliveryService deliveries, IOrderTransitionService transitions, UserManager<AppUser> users,
                               IStringLocalizer<SharedResource> loc) : Controller
{
    private async Task<AppUser> Me() => (await users.GetUserAsync(User))!;

    public async Task<IActionResult> Index()
    {
        var me = await Me();
        if (me.HubId is null) return View(new List<DeliveryRow>());
        return View(await deliveries.KitchenQueueAsync(me.HubId.Value));       // FR40: only their hub
    }

    // Placed -> Confirmed -> Preparing -> Ready. Only these targets are accepted here; the state machine still validates (FR46).
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Advance(int orderId, OrderStatus to)
    {
        if (to is not (OrderStatus.Confirmed or OrderStatus.Preparing or OrderStatus.Ready)) return BadRequest();
        if (!await OwnsOrder(orderId)) return Forbid();                         // Hub A staff cannot touch Hub B's order
        var r = await transitions.ChangeStatusAsync(orderId, to, Roles.KitchenStaff, (await Me()).Id, null);
        if (!r.Ok) TempData["Error"] = loc[r.ErrorKey ?? "Err.InvalidTransition"].Value;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]                                        // FR41: reject a Placed order, reason required
    public async Task<IActionResult> Reject(int orderId, string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) { TempData["Error"] = loc["Err.ReasonRequired"].Value; return RedirectToAction(nameof(Index)); }
        if (!await OwnsOrder(orderId)) return Forbid();
        var r = await transitions.ChangeStatusAsync(orderId, OrderStatus.Cancelled, Roles.KitchenStaff, (await Me()).Id, reason.Trim());
        if (!r.Ok) TempData["Error"] = loc[r.ErrorKey ?? "Err.InvalidTransition"].Value;
        return RedirectToAction(nameof(Index));
    }

    private async Task<bool> OwnsOrder(int orderId)
    {
        var me = await Me();
        var o = await deliveries.GetAsync(orderId);
        return o is not null && me.HubId == o.HubId;
    }
}

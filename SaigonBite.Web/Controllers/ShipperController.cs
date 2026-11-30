using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using SaigonBite.Web.Services.Delivery;

namespace SaigonBite.Web.Controllers;

public sealed record ShipperBoardVm(List<DeliveryRow> Ready, DeliveryRow? Active);

[Authorize(Roles = Roles.Shipper)]
public class ShipperController(IDeliveryService deliveries, IOrderTransitionService transitions, UserManager<AppUser> users,
                               IStringLocalizer<SharedResource> loc) : Controller
{
    private string Me => users.GetUserId(User)!;
    private IActionResult Done(DeliveryResult t)
    {
        if (!t.Ok) TempData["Error"] = loc[t.ErrorKey ?? "Err.InvalidTransition"].Value;
        return RedirectToAction(nameof(Board));
    }

    public async Task<IActionResult> Board() =>
        View(new ShipperBoardVm(await deliveries.ReadyBoardAsync(), await deliveries.ActiveForShipperAsync(Me)));

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Claim(int orderId) => Done(await deliveries.ClaimAsync(orderId, Me));        // FR43

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> PickUp(int orderId)                                                           // Ready -> OutForDelivery
    {
        var o = await deliveries.GetAsync(orderId);
        if (o is null || o.ShipperId != Me) return Forbid();
        return Done(await transitions.ChangeStatusAsync(orderId, OrderStatus.OutForDelivery, Roles.Shipper, Me, null));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Deliver(int orderId, bool cashConfirmed) =>                                  // FR44
        Done(await deliveries.DeliverAsync(orderId, Me, cashConfirmed));

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Fail(int orderId, string? note)                                              // FR45: note required
    {
        if (string.IsNullOrWhiteSpace(note)) return Done(new DeliveryResult(false, "Err.ReasonRequired"));
        var o = await deliveries.GetAsync(orderId);
        if (o is null || o.ShipperId != Me) return Forbid();
        return Done(await transitions.ChangeStatusAsync(orderId, OrderStatus.Failed, Roles.Shipper, Me, note.Trim()));
    }
}

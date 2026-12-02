using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using SaigonBite.Business.Common;
using SaigonBite.Business.Deliveries;
using SaigonBite.Data.Entities;
using SaigonBite.Web.Infrastructure;
using SaigonBite.Web.ViewModels;

namespace SaigonBite.Web.Controllers;

/// <summary>UC6 Kitchen Staff screens (523K0043): the queue of the staff member's own hub only (FR40).</summary>
[Authorize(Roles = Roles.KitchenStaff)]
[Route("kitchen")]
public sealed class KitchenController : Controller
{
    private readonly IDeliveryService _deliveries;
    private readonly IOrderTransitionService _transitions;
    private readonly IStringLocalizer<SharedResource> _l;

    public KitchenController(IDeliveryService deliveries, IOrderTransitionService transitions, IStringLocalizer<SharedResource> l)
    {
        _deliveries = deliveries;
        _transitions = transitions;
        _l = l;
    }

    private int? MyHub => int.TryParse(User.FindFirstValue(ClaimsExtensions.HubIdClaim), out var h) ? h : null;

    [HttpGet("")]
    public async Task<IActionResult> Index() =>
        View(MyHub is { } hub ? await _deliveries.KitchenQueueAsync(hub) : Array.Empty<DeliveryRow>());

    // Placed -> Confirmed -> Preparing -> Ready. Only these targets are accepted here; the state machine still validates (FR46).
    [HttpPost("advance")]
    public async Task<IActionResult> Advance(int orderId, OrderStatus to)
    {
        if (to is not (OrderStatus.Confirmed or OrderStatus.Preparing or OrderStatus.Ready)) return BadRequest();
        if (!await OwnsOrder(orderId)) return Forbid();                       // Hub A staff cannot touch Hub B's order
        return Done(await _transitions.ChangeStatusAsync(orderId, to, User.ToActor(), null));
    }

    [HttpPost("reject")]                                                       // FR41: reject a Placed order, reason required
    public async Task<IActionResult> Reject(int orderId, string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) return Done(ServiceResult.Fail("", "Err.ReasonRequired"));
        if (!await OwnsOrder(orderId)) return Forbid();
        return Done(await _transitions.ChangeStatusAsync(orderId, OrderStatus.Cancelled, User.ToActor(), reason.Trim()));
    }

    private async Task<bool> OwnsOrder(int orderId)
    {
        var o = await _deliveries.GetAsync(orderId);
        return o is not null && MyHub == o.HubId;
    }

    private IActionResult Done(ServiceResult r)
    {
        if (!r.Succeeded) TempData["Error"] = _l.Localize(r.Errors[0]);
        return RedirectToAction(nameof(Index));
    }
}

/// <summary>UC6 Shipper screens (523K0043): claim, pick up, deliver (COD cash confirmation, BR14) or report a failure (FR43-FR45).</summary>
[Authorize(Roles = Roles.Shipper)]
[Route("shipper")]
public sealed class ShipperController : Controller
{
    private readonly IDeliveryService _deliveries;
    private readonly IStringLocalizer<SharedResource> _l;

    public ShipperController(IDeliveryService deliveries, IStringLocalizer<SharedResource> l)
    {
        _deliveries = deliveries;
        _l = l;
    }

    private int Me => User.ToActor().Id;

    private IActionResult Done(ServiceResult r)
    {
        if (!r.Succeeded) TempData["Error"] = _l.Localize(r.Errors[0]);
        return RedirectToAction(nameof(Board));
    }

    [HttpGet("")]
    public async Task<IActionResult> Board() =>
        View(new ShipperBoardVm(await _deliveries.ReadyBoardAsync(), await _deliveries.ActiveForShipperAsync(Me)));

    [HttpPost("claim")]
    public async Task<IActionResult> Claim(int orderId) => Done(await _deliveries.ClaimAsync(orderId, Me));              // FR43

    [HttpPost("pickup")]
    public async Task<IActionResult> PickUp(int orderId) => Done(await _deliveries.PickUpAsync(orderId, Me));            // Ready -> OutForDelivery

    [HttpPost("deliver")]
    public async Task<IActionResult> Deliver(int orderId, bool cashConfirmed) =>                                         // FR44
        Done(await _deliveries.DeliverAsync(orderId, Me, cashConfirmed));

    [HttpPost("fail")]
    public async Task<IActionResult> Fail(int orderId, string? note) => Done(await _deliveries.FailAsync(orderId, Me, note));   // FR45: note required
}

/// <summary>UC6 Admin view of every delivery: assign a shipper (FR43), cancel a Confirmed order (FR42), filter history (FR48).</summary>
[Authorize(Roles = Roles.Admin)]
[Route("admin/deliveries")]
public sealed class AdminDeliveriesController : Controller
{
    private readonly IDeliveryService _deliveries;
    private readonly IOrderTransitionService _transitions;
    private readonly IStringLocalizer<SharedResource> _l;

    public AdminDeliveriesController(IDeliveryService deliveries, IOrderTransitionService transitions, IStringLocalizer<SharedResource> l)
    {
        _deliveries = deliveries;
        _transitions = transitions;
        _l = l;
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(int? hubId, int? shipperId, OrderStatus? status, int? page, int? pageSize)
    {
        var result = await _deliveries.HistoryAsync(hubId, shipperId, status,
                                                    PageInfo.CleanPage(page), PageInfo.CleanSize(pageSize));
        return View(new AdminDeliveriesVm(result.Items, result.Info, await _deliveries.ShippersAsync(),
                                          hubId, shipperId, status));
    }

    [HttpPost("assign")]
    public async Task<IActionResult> Assign(int orderId, int shipperId) => Done(await _deliveries.AssignAsync(orderId, shipperId));

    [HttpPost("cancel")]
    public async Task<IActionResult> Cancel(int orderId, string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) return Done(ServiceResult.Fail("", "Err.ReasonRequired"));
        return Done(await _transitions.ChangeStatusAsync(orderId, OrderStatus.Cancelled, User.ToActor(), reason.Trim()));
    }

    private IActionResult Done(ServiceResult r)
    {
        if (!r.Succeeded) TempData["Error"] = _l.Localize(r.Errors[0]);
        return RedirectToAction(nameof(Index));
    }
}

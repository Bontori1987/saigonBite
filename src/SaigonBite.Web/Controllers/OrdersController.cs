// ---------------------------------------------------------------------------
// Version  : 1.0  (29 Nov 2026, M1 (Hua Thuc Nhi))
// Created  : UC1 Place and Manage Orders, presentation layer (FR21-FR39).
//            Presentation only: it reads the form and the Session cart, checks
//            the role, calls IOrderService and picks a view. No pricing, no
//            lifecycle rule and no AppDbContext here - that is the NFR2
//            separation DependencyInjection.AddSaigonBite states.
// ---------------------------------------------------------------------------

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using SaigonBite.Business.Hubs;
using SaigonBite.Business.Orders;
using SaigonBite.Domain.Pricing;
using SaigonBite.Web.Infrastructure;

namespace SaigonBite.Web.Controllers;

public sealed record OrderIndexViewModel(IReadOnlyList<OrderListItem> Orders);

/// <summary>One cart row, already joined to the menu so the view never looks a price up itself.</summary>
public sealed record CartRow(
    int MenuItemId, string BrandName, string Name, decimal UnitPrice, int Quantity,
    decimal LineTotal, bool IsAvailable);

/// <summary>
/// Step 1 of placing an order: where it goes and which kitchen cooks it (FR21, FR22).
/// Split from the dish list so each screen answers one question and maps to one group of
/// requirements, which also keeps a screenshot of it usable as evidence for those two.
/// </summary>
public sealed class OrderStartViewModel
{
    public IReadOnlyList<AddressOption> Addresses { get; set; } = Array.Empty<AddressOption>();
    public IReadOnlyList<HubOption> Hubs { get; set; } = Array.Empty<HubOption>();
    public int? AddressId { get; set; }
    public int? HubId { get; set; }

    // The hub list is split for the page rather than filtered in the service, because FR22 needs the
    // refused hubs on screen too: a customer told "this kitchen is full" has to see the alternatives.
    // Both groups read the decision the business layer already made (BR2 + BR8); nothing is re-judged.
    public IReadOnlyList<HubOption> AvailableHubs => Hubs.Where(h => h.CanTakeOrders).ToList();
    public IReadOnlyList<HubOption> BlockedHubs => Hubs.Where(h => !h.CanTakeOrders).ToList();

    /// <summary>
    /// The closest kitchen that can actually take the order, which is also the cheapest delivery fee
    /// under BR3. HubsForAsync already sorts by distance, so this is the first usable entry.
    ///
    /// Deliberately not "the cheapest hub": BR7 takes 10% off the food at a Quiet kitchen, which on a
    /// normal basket outweighs any BR3 band difference, so the cheapest hub can be a farther one. Ranking
    /// by real cost would mean pricing the basket against every hub, and that belongs to the pricing
    /// engine, not to a view model. The Quiet badge already tells the customer where the discount is.
    /// </summary>
    public int? RecommendedHubId => Hubs.FirstOrDefault(h => h.CanTakeOrders)?.Id;
}

/// <summary>Step 2: the chosen kitchen's dishes and the cart (FR23).</summary>
public sealed class MenuViewModel
{
    public HubOption Hub { get; set; } = null!;
    public AddressOption? Address { get; set; }
    public IReadOnlyList<MenuItemOption> Menu { get; set; } = Array.Empty<MenuItemOption>();
    public IReadOnlyList<CartRow> Cart { get; set; } = Array.Empty<CartRow>();
    public decimal CartSubtotal => Cart.Sum(c => c.LineTotal);

    // The kitchen was re-checked when this page was built, so only the cart can still block checkout.
    public bool CanCheckout => Cart.Count > 0 && Cart.All(c => c.IsAvailable);
}

public sealed record CheckoutViewModel(
    OrderQuote Quote, AddressOption? Address, string? VoucherCode, PaymentMethod Selected);

public sealed record OrderEditViewModel(OrderDetailView Order, IReadOnlyList<MenuItemOption> Menu);

/// <summary>
/// UC1 Place and Manage Orders (523C0021). Only a customer may reach it: the kitchen and the
/// shipper move an order through its lifecycle in UC6, not here (NFR4).
/// </summary>
[Authorize(Roles = Roles.Customer)]
[Route("orders")]
public sealed class OrdersController : Controller
{
    private readonly IOrderService _orders;
    private readonly IStringLocalizer<SharedResource> _l;

    public OrdersController(IOrderService orders, IStringLocalizer<SharedResource> l)
    {
        _orders = orders;
        _l = l;
    }

    // ---------------- My orders (FR37)

    [HttpGet("")]
    public async Task<IActionResult> Index() =>
        View(new OrderIndexViewModel(await _orders.MineAsync(User.ToActor().Id)));

    // ---------------- Step 1: address and kitchen (FR21, FR22)

    [HttpGet("new")]
    public async Task<IActionResult> Start()
    {
        var cart = HttpContext.Session.Cart();
        var vm = new OrderStartViewModel
        {
            Addresses = await _orders.AddressesAsync(User.ToActor().Id)
        };

        // First visit: start at the customer's first address instead of an empty page.
        cart.AddressId ??= vm.Addresses.FirstOrDefault()?.Id;
        vm.AddressId = cart.AddressId;

        if (cart.AddressId is { } addressId)
            vm.Hubs = await _orders.HubsForAsync(addressId);

        // A hub kept in the session that no longer appears for this address is dropped, so the
        // page cannot offer a kitchen the customer is not allowed to order from (BR2).
        if (cart.HubId is { } hubId && vm.Hubs.All(h => h.Id != hubId))
        {
            cart.HubId = null;
            cart.Items.Clear();
        }

        vm.HubId = cart.HubId;
        HttpContext.Session.SaveCart(cart);
        return View(vm);
    }

    /// <summary>
    /// FR21. The hub list depends on the address, so changing the address re-measures every
    /// distance. The items stay: the menu belongs to the hub, not to the address.
    /// </summary>
    [HttpPost("new/address")]
    public IActionResult ChooseAddress(int addressId)
    {
        var cart = HttpContext.Session.Cart();
        cart.AddressId = addressId;
        HttpContext.Session.SaveCart(cart);
        return RedirectToAction(nameof(Start));
    }

    /// <summary>Picking a kitchen is what finishes step 1, so it moves the customer on to the dishes.</summary>
    [HttpPost("new/hub")]
    public IActionResult ChooseHub(int hubId)
    {
        var cart = HttpContext.Session.Cart();
        var had = cart.Items.Count;
        cart.SwitchHub(hubId);
        HttpContext.Session.SaveCart(cart);

        if (had > 0 && cart.Items.Count == 0)
            TempData["Flash"] = _l["You switched kitchen, so the cart was emptied: each kitchen cooks its own brands."].Value;

        return RedirectToAction(nameof(Menu));
    }

    // ---------------- Step 2: the dishes (FR23)

    [HttpGet("menu")]
    public async Task<IActionResult> Menu()
    {
        var cart = HttpContext.Session.Cart();
        if (cart.HubId is null || cart.AddressId is null) return RedirectToAction(nameof(Start));

        var actor = User.ToActor();
        var hubs = await _orders.HubsForAsync(cart.AddressId.Value);
        var hub = hubs.FirstOrDefault(h => h.Id == cart.HubId);

        // A kitchen can fill up (BR8) between choosing it and browsing its menu, and it is kinder to
        // say so here than to let the customer fill a cart and be refused at checkout.
        if (hub is null || !hub.CanTakeOrders)
        {
            cart.HubId = null;
            cart.Items.Clear();
            HttpContext.Session.SaveCart(cart);
            TempData["Error"] = _l["That kitchen can no longer take your order. Please choose another one."].Value;
            return RedirectToAction(nameof(Start));
        }

        var menu = await _orders.MenuAsync(hub.Id);
        var addresses = await _orders.AddressesAsync(actor.Id);
        var vm = new MenuViewModel
        {
            Hub = hub,
            Address = addresses.FirstOrDefault(a => a.Id == cart.AddressId),
            Menu = menu,
            Cart = BuildCart(cart, menu)
        };

        HttpContext.Session.SaveCart(cart);   // BuildCart drops any dish that left the menu
        return View(vm);
    }

    /// <summary>FR23. One action for add, set and remove, so the cart has a single entry point.</summary>
    [HttpPost("menu/cart")]
    public IActionResult UpdateCart(int menuItemId, int quantity, string? op)
    {
        var cart = HttpContext.Session.Cart();
        switch (op)
        {
            case "remove": cart.Set(menuItemId, 0); break;
            case "set":    cart.Set(menuItemId, quantity); break;
            default:       cart.Add(menuItemId, Math.Max(1, quantity)); break;
        }
        HttpContext.Session.SaveCart(cart);

        // "set" and "remove" can only be reached from inside the cart drawer, and every post reloads
        // the page, which closes it. Reopening it leaves the customer where they were. "add" comes
        // from the menu list instead, where opening the drawer would cover what they are browsing -
        // the count on the cart bar is the feedback there.
        if (op is "set" or "remove") TempData["OpenCart"] = true;

        return RedirectToAction(nameof(Menu));
    }

    [HttpPost("menu/clear")]
    public IActionResult ClearCart()
    {
        var cart = HttpContext.Session.Cart();
        cart.Items.Clear();
        cart.VoucherCode = null;
        HttpContext.Session.SaveCart(cart);
        return RedirectToAction(nameof(Menu));
    }

    // ---------------- Checkout (FR25-FR35)

    /// <summary>
    /// FR25. The breakdown is asked of the business layer every time the page is drawn and is never
    /// cached in the session: the hub's load, the rain flag and the rush window all move on their
    /// own, and a stale total would be a price the customer was never charged (BR17).
    /// </summary>
    [HttpGet("checkout")]
    public async Task<IActionResult> Checkout()
    {
        var cart = HttpContext.Session.Cart();
        if (cart.IsEmpty || cart.HubId is null || cart.AddressId is null)
            return RedirectToAction(nameof(Menu));

        var actor = User.ToActor();
        var quote = await _orders.QuoteAsync(cart.ToDraft(), actor);

        if (!quote.Succeeded)
        {
            TempData["Error"] = _l.Localize(quote.Errors[0]);

            // BR14 is the one rejection the customer can fix without touching the cart: the cash
            // limit depends on the total, so a method that was allowed before the cart grew is
            // refused now. Dropping back to the default keeps them on this page instead of sending
            // them to the menu to fix something that is not wrong with the menu. The second quote
            // cannot fail the same way, because the fallback is never cash.
            if (quote.Errors.Any(e => e.Field == nameof(OrderDraft.PaymentMethod))
                && cart.PaymentMethod is not null)
            {
                cart.PaymentMethod = null;
                HttpContext.Session.SaveCart(cart);
                return RedirectToAction(nameof(Checkout));
            }

            // The rest go back to the step that can actually fix them: BR2 and BR8 mean picking
            // another kitchen, BR1 and BR12 mean changing the cart.
            return quote.Errors[0].Field is nameof(OrderDraft.HubId) or nameof(OrderDraft.AddressId)
                ? RedirectToAction(nameof(Start))
                : RedirectToAction(nameof(Menu));
        }

        var q = quote.Value!;

        // BR13: keep the stored choice only while it is still one of the allowed methods.
        if (cart.PaymentMethod is null || !q.AllowedPaymentMethods.Contains(cart.PaymentMethod.Value))
        {
            cart.PaymentMethod = q.AllowedPaymentMethods.FirstOrDefault();
            HttpContext.Session.SaveCart(cart);
        }

        var addresses = await _orders.AddressesAsync(actor.Id);
        return View(new CheckoutViewModel(
            q,
            addresses.FirstOrDefault(a => a.Id == cart.AddressId),
            cart.VoucherCode,
            cart.PaymentMethod!.Value));
    }

    /// <summary>
    /// FR28 and FR33. A voucher code or a payment method only changes the draft; the new total is
    /// produced by re-asking for a quote, never by adjusting the previous one in the view.
    /// </summary>
    [HttpPost("checkout")]
    public IActionResult Checkout(string? voucherCode, PaymentMethod? paymentMethod)
    {
        var cart = HttpContext.Session.Cart();
        cart.VoucherCode = string.IsNullOrWhiteSpace(voucherCode) ? null : voucherCode.Trim();
        if (paymentMethod is { } m) cart.PaymentMethod = m;
        HttpContext.Session.SaveCart(cart);
        return RedirectToAction(nameof(Checkout));
    }

    // ---------------- Place (FR35, FR36)

    [HttpPost("place")]
    public async Task<IActionResult> Place(PaymentMethod paymentMethod, string? voucherCode)
    {
        var cart = HttpContext.Session.Cart();
        if (cart.IsEmpty) return RedirectToAction(nameof(Menu));

        cart.PaymentMethod = paymentMethod;
        cart.VoucherCode = string.IsNullOrWhiteSpace(voucherCode) ? null : voucherCode.Trim();
        HttpContext.Session.SaveCart(cart);

        var result = await _orders.PlaceAsync(cart.ToDraft(), User.ToActor());
        if (!result.Succeeded)
        {
            TempData["Error"] = _l.Localize(result.Errors[0]);
            return RedirectToAction(nameof(Checkout));
        }

        // The cart is emptied only once the order exists, so a declined gateway or a refused rule
        // leaves the customer's choices intact rather than making them start again.
        HttpContext.Session.ClearCart();
        TempData["Flash"] = _l["Your order was placed. You can follow it here and cancel it until the kitchen starts cooking."].Value;
        return RedirectToAction(nameof(Details), new { id = result.Value });
    }

    // ---------------- Track (FR37)

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id)
    {
        var order = await _orders.DetailAsync(id, User.ToActor());
        return order is null ? NotFound() : View(order);
    }

    // ---------------- Change the items (FR38)

    [HttpGet("{id:int}/edit")]
    public async Task<IActionResult> Edit(int id)
    {
        var order = await _orders.DetailAsync(id, User.ToActor());
        if (order is null) return NotFound();

        if (!order.CanEdit)
        {
            TempData["Error"] = _l["Items can only be changed while the order is still Placed."].Value;
            return RedirectToAction(nameof(Details), new { id });
        }

        return View(new OrderEditViewModel(order, await _orders.MenuAsync(order.HubId)));
    }

    [HttpPost("{id:int}/edit")]
    public async Task<IActionResult> Edit(int id, int[] menuItemIds, int[] quantities)
    {
        // The form posts every item of the hub's menu with its quantity, zero included, so one
        // submit covers changing an amount, dropping a dish and adding a new one (FR38).
        var lines = menuItemIds
            .Zip(quantities, (itemId, qty) => new CartLine(itemId, qty))
            .Where(l => l.Quantity > 0)
            .ToList();

        var result = await _orders.EditLinesAsync(id, lines, User.ToActor());
        if (!result.Succeeded)
        {
            TempData["Error"] = _l.Localize(result.Errors[0]);
            return RedirectToAction(nameof(Edit), new { id });
        }

        TempData["Flash"] = _l["The items were changed and the order was re-priced with the conditions it was placed under."].Value;
        return RedirectToAction(nameof(Details), new { id });
    }

    // ---------------- Cancel (FR39)

    [HttpPost("{id:int}/cancel")]
    public async Task<IActionResult> Cancel(int id, string? reason)
    {
        var result = await _orders.CancelAsync(id, string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(), User.ToActor());

        if (!result.Succeeded)
            TempData["Error"] = _l.Localize(result.Errors[0]);
        else
            TempData["Flash"] = _l["The order was cancelled. Anything already paid online is refunded in full."].Value;

        return RedirectToAction(nameof(Details), new { id });
    }

    // ---------------- Helpers

    /// <summary>
    /// Joins the session cart to the hub's menu. An item that has vanished from the menu since it
    /// was added is dropped here rather than carried to the checkout, where the business layer
    /// would refuse the whole draft over it.
    /// </summary>
    private static IReadOnlyList<CartRow> BuildCart(CartState cart, IReadOnlyList<MenuItemOption> menu)
    {
        var byId = menu.ToDictionary(m => m.Id);
        var rows = new List<CartRow>();

        foreach (var (itemId, quantity) in cart.Items.ToList())
        {
            if (!byId.TryGetValue(itemId, out var item)) { cart.Items.Remove(itemId); continue; }
            rows.Add(new CartRow(item.Id, item.BrandName, item.Name, item.Price, quantity,
                                 item.Price * quantity, item.IsAvailable));
        }

        return rows.OrderBy(r => r.BrandName).ThenBy(r => r.Name).ToList();
    }
}

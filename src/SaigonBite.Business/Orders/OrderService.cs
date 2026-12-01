// ---------------------------------------------------------------------------
// Version  : 1.0  (29 Nov 2026, M1 (Hua Thuc Nhi))
// Created  : UC1 Place and Manage Orders (FR21-FR39). This is the only place
//            that turns a customer's choices into ORDERS, ORDER_LINE and
//            PRICE_SNAPSHOT rows, and the only caller of PricingEngine in the
//            application. Every rule it applies lives in SaigonBite.Domain;
//            nothing is re-implemented here.
// ---------------------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using SaigonBite.Business.Common;
using SaigonBite.Business.Hubs;
using SaigonBite.Business.Payments;
using SaigonBite.Business.Settings;
using SaigonBite.Data;
using SaigonBite.Domain.Orders;
using SaigonBite.Domain.Payments;
using SaigonBite.Domain.Pricing;
using DataEntities = SaigonBite.Data.Entities;

namespace SaigonBite.Business.Orders;

public interface IOrderService
{
    Task<IReadOnlyList<AddressOption>> AddressesAsync(int customerId);
    Task<IReadOnlyList<HubOption>> HubsForAsync(int addressId);
    Task<IReadOnlyList<MenuItemOption>> MenuAsync(int hubId);

    /// <summary>Prices a draft without writing anything (FR25). Used by the checkout preview.</summary>
    Task<ServiceResult<OrderQuote>> QuoteAsync(OrderDraft draft, Actor actor);

    /// <summary>Writes the order, its lines, its snapshot and its first payment (FR35, FR36).</summary>
    Task<ServiceResult<int>> PlaceAsync(OrderDraft draft, Actor actor);

    Task<IReadOnlyList<OrderListItem>> MineAsync(int customerId);
    Task<OrderDetailView?> DetailAsync(int orderId, Actor actor);

    /// <summary>FR38: change the items of an order that is still Placed, re-pricing from the snapshot (BR17).</summary>
    Task<ServiceResult> EditLinesAsync(int orderId, IReadOnlyList<CartLine> lines, Actor actor);

    /// <summary>FR39: the customer cancels. BR16 refunds an online payment in full.</summary>
    Task<ServiceResult> CancelAsync(int orderId, string? reason, Actor actor);
}

public sealed class OrderService : IOrderService
{
    private readonly AppDbContext _db;
    private readonly IHubLoadCalculator _load;
    private readonly ISystemSettingService _settings;
    private readonly IPaymentService _payments;
    private readonly IClock _clock;

    public OrderService(AppDbContext db, IHubLoadCalculator load, ISystemSettingService settings,
                        IPaymentService payments, IClock clock)
    {
        _db = db;
        _load = load;
        _settings = settings;
        _payments = payments;
        _clock = clock;
    }

    // ---- Choosing where to order from ----------------------------------------------------

    public async Task<IReadOnlyList<AddressOption>> AddressesAsync(int customerId) =>
        await _db.Addresses.AsNoTracking()
            .Where(a => a.CustomerId == customerId && !a.IsDeleted)
            .OrderBy(a => a.Id)
            .Select(a => new AddressOption(a.Id, a.Label,
                a.RoomNumber == null ? a.StreetOrHotel : a.StreetOrHotel + ", room " + a.RoomNumber))
            .ToListAsync();

    /// <summary>
    /// FR21 and FR22. Every active hub is returned, sorted by distance, with its live load, rather
    /// than only the ones that can take the order. The view needs the rejected ones too: FR22 asks
    /// the customer to pick another hub, which it cannot do if the alternatives are filtered out here.
    /// </summary>
    public async Task<IReadOnlyList<HubOption>> HubsForAsync(int addressId)
    {
        var address = await _db.Addresses.AsNoTracking().FirstOrDefaultAsync(a => a.Id == addressId);
        if (address is null) return Array.Empty<HubOption>();

        var hubs = await _db.Hubs.AsNoTracking()
            .Select(h => new { h.Id, h.Name, h.District, h.Latitude, h.Longitude })
            .ToListAsync();

        var loads = await _load.GetLoadsAsync(hubs.Select(h => h.Id));

        return hubs
            .Select(h => new HubOption(
                h.Id, h.Name, h.District,
                DistanceKm(address.Latitude, address.Longitude, h.Latitude, h.Longitude),
                loads[h.Id]))
            .OrderBy(h => h.DistanceKm)
            .ToList();
    }

    /// <summary>
    /// FR23. Only items of brands this hub actually cooks, and only items that still exist.
    /// Unavailable items are returned rather than hidden, so the cart can grey them out instead of
    /// silently dropping something the customer had already chosen.
    /// </summary>
    public async Task<IReadOnlyList<MenuItemOption>> MenuAsync(int hubId)
    {
        var brandIds = await _db.HubBrands.AsNoTracking()
            .Where(hb => hb.HubId == hubId)
            .Select(hb => hb.BrandId)
            .ToListAsync();

        return await _db.MenuItems.AsNoTracking()
            .Where(m => brandIds.Contains(m.BrandId) && !m.IsDeleted)
            .OrderBy(m => m.Brand!.Name).ThenBy(m => m.Category).ThenBy(m => m.NameEn)
            .Select(m => new MenuItemOption(
                m.Id, m.Brand!.Name, m.NameEn, m.Category, m.Price, m.ImageUrl, m.IsAvailable))
            .ToListAsync();
    }

    // ---- Pricing a draft -----------------------------------------------------------------

    public async Task<ServiceResult<OrderQuote>> QuoteAsync(OrderDraft draft, Actor actor)
    {
        var ctx = await LoadDraftContextAsync(draft, actor);
        if (!ctx.Succeeded) return ServiceResult<OrderQuote>.From(ctx);

        var c = ctx.Value!;
        var result = PricingEngine.Calculate(c.Request);

        if (!result.IsAccepted)
            return ServiceResult<OrderQuote>.From(RejectionToError(result.Reason, c));

        var quote = new OrderQuote(
            Lines:                  c.QuotedLines,
            Breakdown:              result.Breakdown!,
            Hub:                    c.Hub,
            DistanceKm:             c.Request.DistanceKm,
            IsHeavyRain:            c.Request.IsHeavyRain,
            QuietDiscountApplies:   result.Breakdown!.QuietDiscount > 0,
            VoucherCode:            c.VoucherCode,
            VoucherIgnoredReason:   c.VoucherIgnoredReason,
            AllowedPaymentMethods:  _payments.MethodsFor(c.CustomerType));

        return ServiceResult<OrderQuote>.Ok(quote);
    }

    // ---- Placing -------------------------------------------------------------------------

    public async Task<ServiceResult<int>> PlaceAsync(OrderDraft draft, Actor actor)
    {
        var ctx = await LoadDraftContextAsync(draft, actor);
        if (!ctx.Succeeded) return ServiceResult<int>.From(ctx);

        var c = ctx.Value!;

        // BR13 is enforced by the resolver, but refusing here as well means the customer sees a
        // field error on the form instead of a declined payment after the order already exists.
        if (!_payments.MethodsFor(c.CustomerType).Contains(draft.PaymentMethod))
            return ServiceResult<int>.From(ServiceResult.Fail(
                nameof(OrderDraft.PaymentMethod),
                "That payment method is not available for your customer type."));

        var result = PricingEngine.Calculate(c.Request);
        if (!result.IsAccepted)
            return ServiceResult<int>.From(RejectionToError(result.Reason, c));

        var b = result.Breakdown!;
        var now = _clock.Now;

        var order = new DataEntities.Order
        {
            Code           = await NextCodeAsync(now),
            CustomerId     = actor.Id,
            HubId          = c.Hub.Id,
            AddressId      = draft.AddressId,
            VoucherId      = c.Voucher?.Id,
            Status         = DataEntities.OrderStatus.Placed,
            PaymentMethod  = draft.PaymentMethod.ToData(),
            PlacedAt       = now,
            RoundedTotal   = b.RoundedTotal,
            IsCashCollected = false
        };

        foreach (var line in c.QuotedLines)
            order.Lines.Add(new DataEntities.OrderLine
            {
                MenuItemId = line.MenuItemId,
                UnitPrice  = line.UnitPrice,    // BR17: the price is frozen at placement
                Quantity   = line.Quantity
            });

        // FR36: the conditions and all nine components are stored, so the order can be re-priced
        // later and reproduce exactly this total (NFR6c).
        order.Snapshot = new DataEntities.PriceSnapshot
        {
            PlacedAt          = c.Request.PlacedAt,
            ActiveOrdersAtHub = c.Request.ActiveOrdersAtHub,
            HubCapacity       = c.Request.HubCapacity,
            IsHeavyRain       = c.Request.IsHeavyRain,
            DistanceKm        = c.Request.DistanceKm,
            Subtotal          = b.Subtotal,
            QuietDiscount     = b.QuietDiscount,
            VoucherDiscount   = b.VoucherDiscount,
            FoodTotal         = b.FoodTotal,
            DeliveryFee       = b.DeliveryFee,
            RushSurcharge     = b.RushSurcharge,
            RainSurcharge     = b.RainSurcharge,
            RawTotal          = b.RawTotal,
            RoundedTotal      = b.RoundedTotal,

            // BR17: the voucher's terms are frozen here, next to the nine components. VoucherId
            // alone would not be enough. An FR38 edit changes the items, so S changes, so V has to
            // be worked out again — and it must use the terms that were in force when the order was
            // placed, not whatever an admin has edited the voucher to since. Copying the four terms
            // that feed BR9 makes the order self-contained: the voucher row can be edited, switched
            // off or soft-deleted afterwards without ever changing what this order re-prices to.
            // The three remaining fields BR9 reads - IsActive and the two dates - are not copied:
            // ResolveVoucherAsync has already refused an inactive or out-of-window voucher, so a
            // voucher reaching this point was live at PlacedAt by construction, and these columns
            // existing is the record of that.
            VoucherType        = c.Voucher?.Type,
            VoucherValue       = c.Voucher?.Value,
            VoucherMaxDiscount = c.Voucher?.MaxDiscount,
            VoucherMinSubtotal = c.Voucher?.MinSubtotal
        };

        // FR47: the lifecycle starts with a history row, so the timeline has no gap at the front.
        order.History.Add(new DataEntities.OrderStatusHistory
        {
            FromStatus = null,
            ToStatus   = DataEntities.OrderStatus.Placed,
            ActorId    = actor.Id,
            At         = now
        });

        _db.Orders.Add(order);
        await _db.SaveChangesAsync();

        // FR35: charge after the order exists, because the payment row needs its id. A declined
        // charge leaves the order Placed and unpaid rather than rolling it back, which is what the
        // customer expects when a gateway fails: the order is there and can be paid again.
        var payment = await _payments.PayAsync(
            new PaymentRequest(order.Id, b.RoundedTotal, c.CustomerType), draft.PaymentMethod);

        if (payment.Status == PaymentStatus.Declined)
            return ServiceResult<int>.From(ServiceResult.Fail("", "The payment was declined. Your order is saved and can be paid again."));

        return ServiceResult<int>.Ok(order.Id);
    }

    // ---- Reading -------------------------------------------------------------------------

    public async Task<IReadOnlyList<OrderListItem>> MineAsync(int customerId)
    {
        // Projected to an anonymous type first and mapped in memory afterwards: ToDomain is a C#
        // method, and EF cannot translate it into SQL inside the Select.
        var rows = await _db.Orders.AsNoTracking()
            .Where(o => o.CustomerId == customerId)
            .OrderByDescending(o => o.PlacedAt)
            .Select(o => new
            {
                o.Id, o.Code, o.PlacedAt, HubName = o.Hub!.Name,
                o.Status, o.RoundedTotal, o.PaymentMethod, LineCount = o.Lines.Count
            })
            .ToListAsync();

        return rows
            .Select(r => new OrderListItem(
                r.Id, r.Code, r.PlacedAt, r.HubName, ToDomain(r.Status),
                r.RoundedTotal, r.PaymentMethod.ToDomain(), r.LineCount))
            .ToList();
    }

    public async Task<OrderDetailView?> DetailAsync(int orderId, Actor actor)
    {
        // IgnoreQueryFilters is deliberate and is the FR17 requirement: a menu item or an address
        // that was soft-deleted after this order was placed must still appear in its history. The
        // global filters on MenuItem and Address would otherwise drop the line, or the whole order.
        var o = await _db.Orders.AsNoTracking().IgnoreQueryFilters()
            .Include(x => x.Hub)
            .Include(x => x.Address)
            .Include(x => x.Voucher)
            .Include(x => x.Snapshot)
            .Include(x => x.Lines).ThenInclude(l => l.MenuItem)
            .Include(x => x.History).ThenInclude(h => h.Actor)
            .FirstOrDefaultAsync(x => x.Id == orderId);

        if (o is null) return null;

        // A customer may only open their own order (NFR4 role-based access).
        if (actor.Role == DataEntities.UserRole.Customer && o.CustomerId != actor.Id) return null;

        var s = o.Snapshot;
        var breakdown = s is null
            ? new PriceBreakdown(0, 0, 0, 0, 0, 0, 0, 0, o.RoundedTotal)
            : new PriceBreakdown(s.Subtotal, s.QuietDiscount, s.VoucherDiscount, s.FoodTotal,
                                 s.DeliveryFee, s.RushSurcharge, s.RainSurcharge, s.RawTotal, s.RoundedTotal);

        return new OrderDetailView(
            Id:              o.Id,
            Code:            o.Code,
            PlacedAt:        o.PlacedAt,
            // Carried out so the FR38 edit page can offer the rest of this hub's menu, not only
            // the lines the order already has.
            HubId:           o.HubId,
            HubName:         o.Hub?.Name ?? "",
            DeliveryAddress: o.Address is null ? "" : o.Address.StreetOrHotel,
            Status:          ToDomain(o.Status),
            PaymentMethod:   o.PaymentMethod.ToDomain(),
            IsCashCollected: o.IsCashCollected,
            CancelReason:    o.CancelReason,
            Lines:           o.Lines.Select(l => new QuotedLine(
                                 l.MenuItemId, l.MenuItem?.NameEn ?? "(removed item)",
                                 l.UnitPrice, l.Quantity, l.UnitPrice * l.Quantity)).ToList(),
            Breakdown:       breakdown,
            DistanceKm:      s?.DistanceKm ?? 0,
            IsHeavyRain:     s?.IsHeavyRain ?? false,
            VoucherCode:     o.Voucher?.Code,
            Timeline:        o.History.OrderBy(h => h.At)
                              .Select(h => new OrderTimelineEntry(
                                  h.FromStatus is null ? null : ToDomain(h.FromStatus.Value),
                                  ToDomain(h.ToStatus),
                                  h.Actor?.FullName ?? "",
                                  h.At, h.Reason))
                              .ToList());
    }

    // ---- Changing ------------------------------------------------------------------------

    public async Task<ServiceResult> EditLinesAsync(int orderId, IReadOnlyList<CartLine> lines, Actor actor)
    {
        // Voucher is deliberately not included: BR17 re-prices from the snapshot's frozen terms, so
        // reading today's voucher row would let an admin's later edit change an order that is
        // already placed. The only exception is the pre-migration fallback further down.
        var order = await _db.Orders
            .Include(o => o.Lines)
            .Include(o => o.Snapshot)
            .FirstOrDefaultAsync(o => o.Id == orderId);

        if (order is null) return ServiceResult.Fail("", "Order not found.");
        if (actor.Role == DataEntities.UserRole.Customer && order.CustomerId != actor.Id)
            return ServiceResult.Fail("", "Order not found.");

        // FR38: only while Placed. The same rule is in the state machine's edge table, but editing
        // items is not a status change, so it is checked here on its own.
        if (order.Status != DataEntities.OrderStatus.Placed)
            return ServiceResult.Fail("", "Items can only be changed while the order is still Placed.");

        if (order.Snapshot is null)
            return ServiceResult.Fail("", "This order has no price snapshot and cannot be re-priced.");

        var items = await LoadMenuItemsAsync(lines.Select(l => l.MenuItemId));
        var missing = lines.Where(l => !items.ContainsKey(l.MenuItemId)).ToList();
        if (missing.Count > 0) return ServiceResult.Fail("", "One of the items is no longer on the menu.");

        // BR17: re-price against the conditions stored at placement, never against today's load,
        // today's rain flag or today's time of day. Only the lines change.
        var s = order.Snapshot;
        var request = new PricingRequest(
            Lines:             lines.Select(l => new OrderLineInput(items[l.MenuItemId].Price, l.Quantity)).ToList(),
            ActiveOrdersAtHub: s.ActiveOrdersAtHub,
            HubCapacity:       s.HubCapacity,
            DistanceKm:        s.DistanceKm,
            PlacedAt:          s.PlacedAt,
            IsHeavyRain:       s.IsHeavyRain,
            Voucher:           await SnapshotVoucherAsync(order),
            PaymentMethod:     order.PaymentMethod.ToDomain());

        var result = PricingEngine.Calculate(request);
        if (!result.IsAccepted)
            return RejectionToError(result.Reason, null);

        var b = result.Breakdown!;

        _db.OrderLines.RemoveRange(order.Lines);
        order.Lines.Clear();
        foreach (var l in lines)
            order.Lines.Add(new DataEntities.OrderLine
            {
                MenuItemId = l.MenuItemId,
                UnitPrice  = items[l.MenuItemId].Price,
                Quantity   = l.Quantity
            });

        s.Subtotal        = b.Subtotal;
        s.QuietDiscount   = b.QuietDiscount;
        s.VoucherDiscount = b.VoucherDiscount;
        s.FoodTotal       = b.FoodTotal;
        s.DeliveryFee     = b.DeliveryFee;
        s.RushSurcharge   = b.RushSurcharge;
        s.RainSurcharge   = b.RainSurcharge;
        s.RawTotal        = b.RawTotal;
        s.RoundedTotal    = b.RoundedTotal;
        order.RoundedTotal = b.RoundedTotal;

        await _db.SaveChangesAsync();
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> CancelAsync(int orderId, string? reason, Actor actor)
    {
        var order = await _db.Orders.FirstOrDefaultAsync(o => o.Id == orderId);
        if (order is null) return ServiceResult.Fail("", "Order not found.");
        if (actor.Role == DataEntities.UserRole.Customer && order.CustomerId != actor.Id)
            return ServiceResult.Fail("", "Order not found.");

        // BR15 decides, not this method and not the view. A hidden button is not a rule (NFR2a).
        var decision = OrderStateMachine.Transition(
            from:            ToDomain(order.Status),
            target:          OrderStatus.Cancelled,
            actor:           ToActorRole(actor.Role),
            paymentMethod:   order.PaymentMethod.ToDomain(),
            isCashCollected: order.IsCashCollected);

        if (!decision.IsAllowed) return ServiceResult.Fail("", decision.Reason!);

        // Captured before the status is changed, or the history row would record
        // Cancelled -> Cancelled and the timeline would lose where the order came from (FR47).
        var previousStatus = order.Status;

        order.Status = DataEntities.OrderStatus.Cancelled;
        order.CancelReason = reason;
        order.History.Add(new DataEntities.OrderStatusHistory
        {
            FromStatus = previousStatus,
            ToStatus   = DataEntities.OrderStatus.Cancelled,
            ActorId    = actor.Id,
            At         = _clock.Now,
            Reason     = reason
        });

        await _db.SaveChangesAsync();

        // BR16: a cancelled order that was paid online is refunded in full. A COD order has nothing
        // to refund, and RefundFullAsync already answers NothingToRefund for it.
        await _payments.RefundFullAsync(orderId);

        return ServiceResult.Ok();
    }

    // ---- Shared loading ------------------------------------------------------------------

    private sealed record DraftContext(
        HubOption Hub,
        PricingRequest Request,
        IReadOnlyList<QuotedLine> QuotedLines,
        CustomerType CustomerType,
        // The resolved row itself, not just its id: PlaceAsync has to copy its four terms into the
        // price snapshot (BR17), and re-reading it there would be a second query for data this
        // method has already loaded.
        DataEntities.Voucher? Voucher,
        string? VoucherCode,
        string? VoucherIgnoredReason);

    /// <summary>
    /// Turns a draft into a PricingRequest. Everything the engine needs is gathered here and
    /// nowhere else, so QuoteAsync and PlaceAsync can never disagree about what was priced.
    /// </summary>
    private async Task<ServiceResult<DraftContext>> LoadDraftContextAsync(OrderDraft draft, Actor actor)
    {
        if (actor.Role != DataEntities.UserRole.Customer)
            return ServiceResult<DraftContext>.From(ServiceResult.Fail("", "Only a customer can place an order."));

        var customer = await _db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == actor.Id);
        if (customer is null)
            return ServiceResult<DraftContext>.From(ServiceResult.Fail("", "Customer not found."));

        var address = await _db.Addresses.AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == draft.AddressId && a.CustomerId == actor.Id);
        if (address is null)
            return ServiceResult<DraftContext>.From(ServiceResult.Fail(nameof(OrderDraft.AddressId), "Choose a delivery address."));

        var hub = await _db.Hubs.AsNoTracking().FirstOrDefaultAsync(h => h.Id == draft.HubId);
        if (hub is null)
            return ServiceResult<DraftContext>.From(ServiceResult.Fail(nameof(OrderDraft.HubId), "That hub is not taking orders."));

        var load = await _load.GetLoadAsync(hub.Id);
        var distance = DistanceKm(address.Latitude, address.Longitude, hub.Latitude, hub.Longitude);
        var hubOption = new HubOption(hub.Id, hub.Name, hub.District, distance, load);

        if (draft.Lines.Count == 0)
            return ServiceResult<DraftContext>.From(ServiceResult.Fail(nameof(OrderDraft.Lines), "Your cart is empty."));

        var items = await LoadMenuItemsAsync(draft.Lines.Select(l => l.MenuItemId));
        foreach (var line in draft.Lines)
        {
            if (!items.TryGetValue(line.MenuItemId, out var item))
                return ServiceResult<DraftContext>.From(ServiceResult.Fail(nameof(OrderDraft.Lines), "One of the items is no longer on the menu."));
            if (!item.IsAvailable)
                return ServiceResult<DraftContext>.From(ServiceResult.Fail(nameof(OrderDraft.Lines), "{0} is sold out right now.", item.NameEn));
        }

        var quoted = draft.Lines
            .Select(l => new QuotedLine(l.MenuItemId, items[l.MenuItemId].NameEn,
                                        items[l.MenuItemId].Price, l.Quantity,
                                        items[l.MenuItemId].Price * l.Quantity))
            .ToList();

        var (voucher, ignoredReason) = await ResolveVoucherAsync(draft.VoucherCode);
        var rain = await _settings.GetHeavyRainAsync();

        var request = new PricingRequest(
            Lines:             quoted.Select(q => new OrderLineInput(q.UnitPrice, q.Quantity)).ToList(),
            ActiveOrdersAtHub: load.ActiveOrders,
            HubCapacity:       load.Capacity,
            DistanceKm:        distance,
            PlacedAt:          _clock.Now,
            IsHeavyRain:       rain.IsOn,
            Voucher:           ToVoucherInput(voucher),
            PaymentMethod:     draft.PaymentMethod);

        return ServiceResult<DraftContext>.Ok(new DraftContext(
            hubOption, request, quoted, customer.CustomerType.ToDomain(),
            voucher, voucher?.Code ?? draft.VoucherCode, ignoredReason));
    }

    private async Task<Dictionary<int, DataEntities.MenuItem>> LoadMenuItemsAsync(IEnumerable<int> ids)
    {
        var list = ids.Distinct().ToList();
        return await _db.MenuItems.AsNoTracking()
            .Where(m => list.Contains(m.Id) && !m.IsDeleted)
            .ToDictionaryAsync(m => m.Id);
    }

    /// <summary>
    /// A code the customer typed that does not resolve is not an error: BR9 says an invalid voucher
    /// is ignored and the order still goes through. The reason is returned so the checkout page can
    /// say why no discount appeared, instead of leaving the customer to guess.
    /// </summary>
    private async Task<(DataEntities.Voucher? Voucher, string? IgnoredReason)> ResolveVoucherAsync(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return (null, null);

        var voucher = await _db.Vouchers.AsNoTracking()
            .FirstOrDefaultAsync(v => v.Code == code.Trim().ToUpperInvariant());

        if (voucher is null)   return (null, "No voucher with that code.");
        if (!voucher.IsActive) return (null, "That voucher is no longer active.");

        var today = _clock.Today;
        if (today < voucher.ValidFrom || today > voucher.ValidTo)
            return (null, "That voucher is outside its validity dates.");

        return (voucher, null);
    }

    // ---- Small helpers -------------------------------------------------------------------

    /// <summary>
    /// A-05: straight-line Haversine distance, rounded to 0.01 km. The specification does not ask
    /// for road distance, and a routing service is out of scope for this project.
    /// </summary>
    internal static decimal DistanceKm(decimal lat1, decimal lon1, decimal lat2, decimal lon2)
    {
        const double earthRadiusKm = 6371.0;
        double ToRad(decimal deg) => (double)deg * Math.PI / 180.0;

        var dLat = ToRad(lat2 - lat1);
        var dLon = ToRad(lon2 - lon1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
              + Math.Cos(ToRad(lat1)) * Math.Cos(ToRad(lat2)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        var km = earthRadiusKm * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        return Math.Round((decimal)km, 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// BR17: the voucher terms an FR38 re-price must use. They come from the order's own price
    /// snapshot, so the result does not depend on the voucher row still existing, still being
    /// switched on, or still saying what it said when the order was placed.
    ///
    /// IsActive and the two dates are rebuilt rather than read. The snapshot does not store them,
    /// because PlaceAsync only ever reaches the snapshot after ResolveVoucherAsync has accepted the
    /// voucher as active and inside its window: a snapshot that names a voucher is itself the
    /// record that the voucher was live at PlacedAt. Handing the engine IsActive = true and a
    /// one-day window on PlacedAt makes those two checks pass as they did at placement, and leaves
    /// the checks that genuinely depend on the new cart - MinSubtotal against the new S, and the
    /// percentage cap - to run against the frozen terms. The alternative, four more columns, would
    /// store the same conclusion three times over.
    /// </summary>
    private async Task<VoucherInput?> SnapshotVoucherAsync(DataEntities.Order order)
    {
        var s = order.Snapshot;

        if (s?.VoucherType is { } type)
        {
            var placedOn = DateOnly.FromDateTime(s.PlacedAt);
            return new VoucherInput(
                Type:        type == DataEntities.VoucherType.Percent ? VoucherType.Percent : VoucherType.Fixed,
                Value:       s.VoucherValue ?? 0m,
                MaxDiscount: s.VoucherMaxDiscount ?? decimal.MaxValue,
                MinSubtotal: s.VoucherMinSubtotal ?? 0m,
                IsActive:    true,
                ValidFrom:   placedOn,
                ValidTo:     placedOn);
        }

        // Orders placed before the AddVoucherSoftDelete migration have VoucherId set but the four
        // snapshot columns NULL. Without this they would silently lose their discount on the first
        // edit. The voucher is fetched in a query of its own, with IgnoreQueryFilters so a since-
        // deleted voucher is still found; folding it into the order query above would have made the
        // soft-delete filter leak into every edit, including the normal path.
        if (order.VoucherId is not { } voucherId) return null;

        var legacy = await _db.Vouchers.AsNoTracking().IgnoreQueryFilters()
            .FirstOrDefaultAsync(v => v.Id == voucherId);

        if (legacy is null) return null;

        // The same argument as above: this order carries a VoucherId, so the voucher was accepted
        // at placement. Reading today's IsActive and dates instead would make a legacy order lose
        // its discount the moment an admin switched the voucher off, which is the bug BR17 exists
        // to prevent. Only the four terms are taken from the row.
        var legacyPlacedOn = DateOnly.FromDateTime(order.Snapshot?.PlacedAt ?? order.PlacedAt);
        return new VoucherInput(
            Type:        legacy.Type == DataEntities.VoucherType.Percent ? VoucherType.Percent : VoucherType.Fixed,
            Value:       legacy.Value,
            MaxDiscount: legacy.MaxDiscount ?? decimal.MaxValue,
            MinSubtotal: legacy.MinSubtotal,
            IsActive:    true,
            ValidFrom:   legacyPlacedOn,
            ValidTo:     legacyPlacedOn);
    }

    private static VoucherInput? ToVoucherInput(DataEntities.Voucher? v) =>
        v is null ? null : new VoucherInput(
            Type:        v.Type == DataEntities.VoucherType.Percent ? VoucherType.Percent : VoucherType.Fixed,
            Value:       v.Value,
            // A percent voucher with no cap is uncapped, so the engine's Math.Min must not bite.
            MaxDiscount: v.MaxDiscount ?? decimal.MaxValue,
            MinSubtotal: v.MinSubtotal,
            IsActive:    v.IsActive,
            ValidFrom:   v.ValidFrom,
            ValidTo:     v.ValidTo);

    /// <summary>Turns an engine rejection into the message the customer sees (FR21, FR22, FR23, FR24, FR34).</summary>
    private static ServiceResult RejectionToError(RejectionReason reason, DraftContext? ctx) => reason switch
    {
        RejectionReason.BelowMinimumSubtotal =>
            ServiceResult.Fail(nameof(OrderDraft.Lines),
                "Your items come to less than the {0} VND minimum. Add something else to the cart.",
                PricingPolicy.MinimumSubtotal),

        RejectionReason.OutsideCoverage =>
            ServiceResult.Fail(nameof(OrderDraft.HubId),
                "This hub is {0} km away, past the {1} km delivery limit. Choose a closer hub.",
                ctx?.Request.DistanceKm ?? 0, PricingPolicy.MaxDistanceKm),

        RejectionReason.HubAtCapacity =>
            ServiceResult.Fail(nameof(OrderDraft.HubId),
                "{0} is at capacity and cannot take new orders. Choose another hub.",
                ctx?.Hub.Name ?? "This hub"),

        RejectionReason.InvalidLineQuantity =>
            ServiceResult.Fail(nameof(OrderDraft.Lines),
                "Each item may be ordered {0} to {1} times.",
                PricingPolicy.MinQuantityPerLine, PricingPolicy.MaxQuantityPerLine),

        RejectionReason.InvalidLineCount =>
            ServiceResult.Fail(nameof(OrderDraft.Lines),
                "An order may hold {0} to {1} different items.",
                PricingPolicy.MinLinesPerOrder, PricingPolicy.MaxLinesPerOrder),

        RejectionReason.CashLimitExceeded =>
            ServiceResult.Fail(nameof(OrderDraft.PaymentMethod),
                "Cash on delivery is limited to {0} VND. Choose another payment method.",
                PricingPolicy.CashLimit),

        _ => ServiceResult.Fail("", "This order cannot be placed.")
    };

    /// <summary>Sequential per day, so a customer can read a code out over the phone (FR37).</summary>
    private async Task<string> NextCodeAsync(DateTime now)
    {
        var dayStart = now.Date;
        var dayEnd = dayStart.AddDays(1);
        var todayCount = await _db.Orders.CountAsync(o => o.PlacedAt >= dayStart && o.PlacedAt < dayEnd);
        return $"SB-{now:yyMMdd}-{todayCount + 1:D4}";
    }

    private static OrderStatus ToDomain(DataEntities.OrderStatus s) => s switch
    {
        DataEntities.OrderStatus.Placed         => OrderStatus.Placed,
        DataEntities.OrderStatus.Confirmed      => OrderStatus.Confirmed,
        DataEntities.OrderStatus.Preparing      => OrderStatus.Preparing,
        DataEntities.OrderStatus.Ready          => OrderStatus.Ready,
        DataEntities.OrderStatus.OutForDelivery => OrderStatus.OutForDelivery,
        DataEntities.OrderStatus.Delivered      => OrderStatus.Delivered,
        DataEntities.OrderStatus.Cancelled      => OrderStatus.Cancelled,
        _                                       => OrderStatus.Failed
    };

    private static ActorRole ToActorRole(DataEntities.UserRole r) => r switch
    {
        DataEntities.UserRole.KitchenStaff => ActorRole.KitchenStaff,
        DataEntities.UserRole.Shipper      => ActorRole.Shipper,
        DataEntities.UserRole.Admin        => ActorRole.Admin,
        _                                  => ActorRole.Customer
    };
}

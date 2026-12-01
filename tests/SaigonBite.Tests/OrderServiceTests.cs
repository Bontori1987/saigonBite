// ---------------------------------------------------------------------------
// Version  : 1.0  (29 Nov 2026, M1 (Hua Thuc Nhi))
// Created  : Integration tests for UC1 Place and Manage Orders (FR21-FR39).
//
//            The 89 pricing tests prove PricingEngine arithmetic without a
//            database. These prove the other half: that OrderService hands the
//            engine the right request, writes what the engine returned, and
//            reads it back unchanged. They therefore run against a real
//            LocalDB schema (CHECK constraints, soft-delete query filters and
//            rowversion included), exactly like the UC2 tests, because the
//            things most likely to break here - a global query filter dropping
//            an order line, a snapshot written from the wrong conditions - are
//            invisible to an in-memory fake.
// ---------------------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using SaigonBite.Business.Orders;
using SaigonBite.Domain.Pricing;
using DataEntities = SaigonBite.Data.Entities;
using DomainOrders = SaigonBite.Domain.Orders;

namespace SaigonBite.Tests;

/// <summary>
/// UC1: quote (FR25), place (FR35, FR36), track (FR37), change items (FR38), cancel (FR39),
/// and the BR1 / BR2 / BR8 / BR9 / BR13 / BR15 / BR16 / BR17 guards around them.
/// </summary>
public class OrderServiceTests
{
    // Every fixture below starts from the same baseline, so the expected totals can be stated once:
    //
    //   Pho Bo 60,000 + Banh Mi 40,000           S  = 100,000
    //   hub load 0 of 50 -> Quiet, 10% of S      Q  =  10,000   (BR7)
    //   no voucher                               V  =       0
    //                                            F  =  90,000
    //   address and hub share a pin, 0.00 km     D  =  15,000   (BR3 band 1)
    //   20 Nov 2026 14:00, outside both windows  R  =       0   (BR4)
    //   rain flag off                            R2 =       0   (BR5)
    //                                            raw= 105,000
    //                                            BR11 rounds to 105,000
    private const decimal PhoPrice = 60_000m, BanhMiPrice = 40_000m;
    private const decimal BaseTotal = 105_000m;

    private sealed class Fixture : IAsyncDisposable
    {
        public TestDb T = null!;
        public DataEntities.Hub Hub = null!;
        public DataEntities.Brand Brand = null!;
        public DataEntities.MenuItem Pho = null!, BanhMi = null!;

        public static async Task<Fixture> CreateAsync(int capacity = 50)
        {
            var t = await (await TestDb.CreateAsync()).WithPeopleAsync();
            var brand = await t.BrandAsync();
            var f = new Fixture
            {
                T = t,
                Brand = brand,
                Hub = await t.HubAsync("Pho Express Hub", capacity, brand)
            };
            f.Pho = await t.MenuItemAsync(brand, "Pho Bo", PhoPrice);
            f.BanhMi = await t.MenuItemAsync(brand, "Banh Mi", BanhMiPrice);
            return f;
        }

        /// <summary>The baseline cart: one of each dish, paid by MoMo.</summary>
        public OrderDraft Draft(PaymentMethod method = PaymentMethod.MoMo, string? voucher = null) => new()
        {
            HubId = Hub.Id,
            AddressId = T.Customer.Addresses[0].Id,
            Lines = { new CartLine(Pho.Id, 1), new CartLine(BanhMi.Id, 1) },
            VoucherCode = voucher,
            PaymentMethod = method
        };

        public Task<int> PlaceAsync(OrderDraft? draft = null) =>
            PlaceOrThrowAsync(draft ?? Draft());

        private async Task<int> PlaceOrThrowAsync(OrderDraft draft)
        {
            var result = await T.Orders().PlaceAsync(draft, T.CustomerActor);
            Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(e => e.Message)));
            return result.Value;
        }

        public ValueTask DisposeAsync() => T.DisposeAsync();
    }

    // ================================================================ QuoteAsync (FR25)

    [Fact(DisplayName = "TC-ORD-01: a quote returns the nine components and the allowed methods, and writes nothing (FR25, BR13)")]
    public async Task Quote_prices_without_writing()
    {
        await using var f = await Fixture.CreateAsync();

        var result = await f.T.Orders().QuoteAsync(f.Draft(), f.T.CustomerActor);

        Assert.True(result.Succeeded);
        var q = result.Value!;
        Assert.Equal(100_000m, q.Breakdown.Subtotal);
        Assert.Equal(10_000m, q.Breakdown.QuietDiscount);     // BR7, the hub is Quiet at 0 of 50
        Assert.Equal(0m, q.Breakdown.VoucherDiscount);
        Assert.Equal(90_000m, q.Breakdown.FoodTotal);
        Assert.Equal(15_000m, q.Breakdown.DeliveryFee);       // BR3 band 1
        Assert.Equal(0m, q.Breakdown.RushSurcharge);
        Assert.Equal(0m, q.Breakdown.RainSurcharge);
        Assert.Equal(BaseTotal, q.Breakdown.RawTotal);
        Assert.Equal(BaseTotal, q.Breakdown.RoundedTotal);
        Assert.True(q.QuietDiscountApplies);
        Assert.Equal(0.00m, q.DistanceKm);
        Assert.Equal(2, q.Lines.Count);

        // BR13: a Local customer is offered the two Vietnamese wallets and cash, never Apple Pay.
        Assert.Equal(
            new[] { PaymentMethod.MoMo, PaymentMethod.VNPay, PaymentMethod.CashOnDelivery },
            q.AllowedPaymentMethods);

        // A quote is a preview: nothing may exist in the database afterwards (FR25).
        await using var check = f.T.NewContext();
        Assert.Equal(0, await check.Orders.CountAsync());
        Assert.Equal(0, await check.Payments.CountAsync());
    }

    [Fact(DisplayName = "TC-ORD-02: a tourist is offered Apple Pay, PayPal and cash, never MoMo (BR13, FR33)")]
    public async Task Quote_offers_tourist_methods()
    {
        await using var f = await Fixture.CreateAsync();
        await f.T.WithTouristAsync();
        var draft = f.Draft();
        draft.AddressId = f.T.Tourist.Addresses[0].Id;
        draft.PaymentMethod = PaymentMethod.PayPal;

        var result = await f.T.Orders().QuoteAsync(draft, f.T.TouristActor);

        Assert.True(result.Succeeded);
        Assert.Equal(
            new[] { PaymentMethod.ApplePay, PaymentMethod.PayPal, PaymentMethod.CashOnDelivery },
            result.Value!.AllowedPaymentMethods);
    }

    [Theory(DisplayName = "TC-ORD-03: an unusable voucher is ignored with a reason, and the order still prices (BR9, FR32)")]
    [InlineData("TC-ORD-03a", "NOSUCHCODE", "No voucher with that code.")]
    [InlineData("TC-ORD-03b", "SWITCHEDOFF", "That voucher is no longer active.")]
    [InlineData("TC-ORD-03c", "EXPIRED", "That voucher is outside its validity dates.")]
    public async Task Quote_ignores_an_unusable_voucher(string id, string code, string expectedReason)
    {
        await using var f = await Fixture.CreateAsync();
        await f.T.VoucherAsync("SWITCHEDOFF", DataEntities.VoucherType.Percent, 10, active: false);
        await f.T.VoucherAsync("EXPIRED", DataEntities.VoucherType.Percent, 10, validFromDays: -30, validToDays: -2);

        var result = await f.T.Orders().QuoteAsync(f.Draft(voucher: code), f.T.CustomerActor);

        // BR9: ignored, not refused. The order can still be placed (UC1 A4).
        Assert.True(result.Succeeded, id);
        Assert.Equal(expectedReason, result.Value!.VoucherIgnoredReason);
        Assert.Equal(0m, result.Value.Breakdown.VoucherDiscount);
        Assert.Equal(BaseTotal, result.Value.Breakdown.RoundedTotal);
    }

    [Fact(DisplayName = "TC-ORD-04: a usable voucher is taken on (S - Q), not on S (BR9, BR10 step 3)")]
    public async Task Quote_applies_a_voucher_after_the_quiet_discount()
    {
        await using var f = await Fixture.CreateAsync();
        await f.T.VoucherAsync("SAIGON10", DataEntities.VoucherType.Percent, 10m, maxDiscount: 50_000m);

        var result = await f.T.Orders().QuoteAsync(f.Draft(voucher: "saigon10"), f.T.CustomerActor);

        Assert.True(result.Succeeded);
        var b = result.Value!.Breakdown;
        Assert.Null(result.Value.VoucherIgnoredReason);
        // 10% of (100,000 - 10,000) = 9,000. Ten percent of S would have been 10,000.
        Assert.Equal(9_000m, b.VoucherDiscount);
        Assert.Equal(81_000m, b.FoodTotal);
        Assert.Equal(96_000m, b.RoundedTotal);
    }

    [Theory(DisplayName = "TC-ORD-05: the engine's refusals reach the customer on the field that caused them (BR1, BR2, BR8, BR12)")]
    [InlineData("TC-ORD-05a", "below-minimum", nameof(OrderDraft.Lines))]
    [InlineData("TC-ORD-05b", "too-far", nameof(OrderDraft.HubId))]
    [InlineData("TC-ORD-05c", "hub-full", nameof(OrderDraft.HubId))]
    [InlineData("TC-ORD-05d", "empty-cart", nameof(OrderDraft.Lines))]
    [InlineData("TC-ORD-05e", "quantity-21", nameof(OrderDraft.Lines))]
    public async Task Rejections_are_reported_on_the_right_field(string id, string scenario, string expectedField)
    {
        await using var f = await Fixture.CreateAsync(capacity: 10);
        var draft = f.Draft();

        switch (scenario)
        {
            case "below-minimum":                       // BR1: 40,000 is under the 50,000 floor
                draft.Lines = [new CartLine(f.BanhMi.Id, 1)];
                break;
            case "too-far":                             // BR2: about 14 km north of the address
                var far = await f.T.HubAsync("Far Hub", 50, f.Brand, latitude: 10.90m);
                draft.HubId = far.Id;
                break;
            case "hub-full":                            // BR8: 9 of 10 is 90%
                await f.T.OrdersAsync(f.Hub, DataEntities.OrderStatus.Confirmed, 9);
                break;
            case "empty-cart":                          // BR12 lower bound
                draft.Lines = [];
                break;
            case "quantity-21":                         // BR12 upper bound + 1
                draft.Lines = [new CartLine(f.Pho.Id, 21)];
                break;
        }

        var quote = await f.T.Orders().QuoteAsync(draft, f.T.CustomerActor);
        var place = await f.T.Orders().PlaceAsync(draft, f.T.CustomerActor);

        Assert.False(quote.Succeeded, id);
        Assert.False(place.Succeeded, id);
        Assert.Equal(expectedField, quote.Errors[0].Field);
        Assert.Equal(expectedField, place.Errors[0].Field);

        // UC1 E1: a refused order leaves nothing behind - no order, no line, no payment.
        await using var check = f.T.NewContext();
        Assert.Equal(scenario == "hub-full" ? 9 : 0, await check.Orders.CountAsync());
        Assert.Equal(0, await check.Payments.CountAsync());
    }

    [Fact(DisplayName = "TC-ORD-06: a dish that is sold out or off the menu stops the order before anything is written (FR23)")]
    public async Task Sold_out_and_removed_dishes_are_refused()
    {
        await using var f = await Fixture.CreateAsync();
        var soldOut = await f.T.MenuItemAsync(f.Brand, "Com Tam", 70_000m, available: false);
        var deleted = await f.T.MenuItemAsync(f.Brand, "Bun Bo", 70_000m, deleted: true);

        var withSoldOut = f.Draft();
        withSoldOut.Lines = [new CartLine(soldOut.Id, 1)];
        var withDeleted = f.Draft();
        withDeleted.Lines = [new CartLine(deleted.Id, 1)];

        var a = await f.T.Orders().PlaceAsync(withSoldOut, f.T.CustomerActor);
        var b = await f.T.Orders().PlaceAsync(withDeleted, f.T.CustomerActor);

        Assert.False(a.Succeeded);
        Assert.Contains("sold out", a.Errors[0].Message);
        Assert.False(b.Succeeded);
        Assert.Contains("no longer on the menu", b.Errors[0].Message);
        await using var check = f.T.NewContext();
        Assert.Equal(0, await check.Orders.CountAsync());
    }

    // ================================================================ PlaceAsync (FR35, FR36)

    [Fact(DisplayName = "TC-ORD-07: placing writes the order, its lines, its snapshot, its first history row and a paid charge (FR35, FR36, FR47)")]
    public async Task Place_writes_everything_once()
    {
        await using var f = await Fixture.CreateAsync();

        var orderId = await f.PlaceAsync();

        await using var check = f.T.NewContext();
        var order = await check.Orders
            .Include(o => o.Lines).Include(o => o.Snapshot).Include(o => o.History).Include(o => o.Payments)
            .SingleAsync(o => o.Id == orderId);

        Assert.Equal("SB-261120-0001", order.Code);                     // sequential per day, readable aloud
        Assert.Equal(DataEntities.OrderStatus.Placed, order.Status);
        Assert.Equal(f.T.Customer.Id, order.CustomerId);
        Assert.Equal(f.Hub.Id, order.HubId);
        Assert.Equal(BaseTotal, order.RoundedTotal);
        Assert.Equal(DataEntities.PaymentMethod.MoMo, order.PaymentMethod);
        Assert.False(order.IsCashCollected);
        Assert.Null(order.VoucherId);

        // BR17: the unit price is copied at placement, not referenced.
        Assert.Equal(2, order.Lines.Count);
        Assert.Equal(PhoPrice, order.Lines.Single(l => l.MenuItemId == f.Pho.Id).UnitPrice);
        Assert.Equal(BanhMiPrice, order.Lines.Single(l => l.MenuItemId == f.BanhMi.Id).UnitPrice);

        // FR36: the conditions, not only the amounts, so the order can be re-priced later (NFR6c).
        var s = order.Snapshot!;
        Assert.Equal(TestDb.Now, s.PlacedAt);
        Assert.Equal(0, s.ActiveOrdersAtHub);
        Assert.Equal(50, s.HubCapacity);
        Assert.False(s.IsHeavyRain);
        Assert.Equal(0.00m, s.DistanceKm);
        Assert.Equal((100_000m, 10_000m, 0m, 90_000m, 15_000m, 0m, 0m, BaseTotal, BaseTotal),
            (s.Subtotal, s.QuietDiscount, s.VoucherDiscount, s.FoodTotal, s.DeliveryFee,
             s.RushSurcharge, s.RainSurcharge, s.RawTotal, s.RoundedTotal));

        // FR47: the lifecycle starts with a row, so the timeline has no gap at the front.
        var history = Assert.Single(order.History);
        Assert.Null(history.FromStatus);
        Assert.Equal(DataEntities.OrderStatus.Placed, history.ToStatus);
        Assert.Equal(f.T.Customer.Id, history.ActorId);

        // FR35: one charge, settled by the simulated gateway.
        var payment = Assert.Single(order.Payments);
        Assert.Equal(DataEntities.PaymentKind.Charge, payment.Kind);
        Assert.Equal(DataEntities.PaymentStatus.Paid, payment.Status);
        Assert.Equal(BaseTotal, payment.Amount);
        Assert.StartsWith("SIM-MOMO-", payment.GatewayRef);
    }

    [Fact(DisplayName = "TC-ORD-08: a stored order re-priced from its snapshot reproduces its total, even after the menu and the hub change (BR17, NFR6c)")]
    public async Task Stored_price_survives_later_changes()
    {
        await using var f = await Fixture.CreateAsync();
        var orderId = await f.PlaceAsync();

        // Everything the price depended on now moves: the menu price, the kitchen capacity and the weather.
        f.Pho.Price = 250_000m;
        f.Hub.KitchenCapacity = 1;
        await f.T.Db.SaveChangesAsync();
        await f.T.SetRainAsync(true);

        await using var check = f.T.NewContext();
        var order = await check.Orders.Include(o => o.Lines).Include(o => o.Snapshot).SingleAsync(o => o.Id == orderId);
        var s = order.Snapshot!;

        Assert.Equal(BaseTotal, order.RoundedTotal);                 // untouched
        Assert.Equal(PhoPrice, order.Lines.Single(l => l.MenuItemId == f.Pho.Id).UnitPrice);
        Assert.False(s.IsHeavyRain);

        // The snapshot alone is enough to reproduce the total: no database, no clock, no settings.
        var replay = PricingEngine.Calculate(new PricingRequest(
            Lines: order.Lines.Select(l => new OrderLineInput(l.UnitPrice, l.Quantity)).ToList(),
            ActiveOrdersAtHub: s.ActiveOrdersAtHub,
            HubCapacity: s.HubCapacity,
            DistanceKm: s.DistanceKm,
            PlacedAt: s.PlacedAt,
            IsHeavyRain: s.IsHeavyRain,
            Voucher: null,
            PaymentMethod: PaymentMethod.MoMo));

        Assert.True(replay.IsAccepted);
        Assert.Equal(order.RoundedTotal, replay.Breakdown!.RoundedTotal);
    }

    [Fact(DisplayName = "TC-ORD-09: order codes run in sequence within the day (FR37)")]
    public async Task Codes_are_sequential_per_day()
    {
        await using var f = await Fixture.CreateAsync();

        await f.PlaceAsync();
        await f.PlaceAsync();
        await f.PlaceAsync();

        await using var check = f.T.NewContext();
        Assert.Equal(
            new[] { "SB-261120-0001", "SB-261120-0002", "SB-261120-0003" },
            await check.Orders.OrderBy(o => o.Id).Select(o => o.Code).ToArrayAsync());
    }

    [Fact(DisplayName = "TC-ORD-10: a tourist paying by MoMo is refused on the payment field and no order is created (BR13, FR33)")]
    public async Task Place_refuses_a_method_the_customer_type_may_not_use()
    {
        await using var f = await Fixture.CreateAsync();
        await f.T.WithTouristAsync();
        var draft = f.Draft(PaymentMethod.MoMo);
        draft.AddressId = f.T.Tourist.Addresses[0].Id;

        var result = await f.T.Orders().PlaceAsync(draft, f.T.TouristActor);

        Assert.False(result.Succeeded);
        Assert.Equal(nameof(OrderDraft.PaymentMethod), result.Errors[0].Field);
        await using var check = f.T.NewContext();
        Assert.Equal(0, await check.Orders.CountAsync());
        Assert.Equal(0, await check.Payments.CountAsync());
    }

    [Fact(DisplayName = "TC-ORD-11: cash on delivery is recorded as pending, not paid, until the shipper confirms it (FR35, FR44)")]
    public async Task Cash_on_delivery_starts_pending()
    {
        await using var f = await Fixture.CreateAsync();

        var orderId = await f.PlaceAsync(f.Draft(PaymentMethod.CashOnDelivery));

        await using var check = f.T.NewContext();
        var payment = await check.Payments.SingleAsync(p => p.OrderId == orderId);
        Assert.Equal(DataEntities.PaymentStatus.Pending, payment.Status);
        Assert.Equal(DataEntities.PaymentMethod.COD, payment.Method);
        Assert.False((await check.Orders.SingleAsync(o => o.Id == orderId)).IsCashCollected);
    }

    [Fact(DisplayName = "TC-ORD-12: only a customer may place an order; staff are refused (NFR4)")]
    public async Task Staff_cannot_place_an_order()
    {
        await using var f = await Fixture.CreateAsync();

        var result = await f.T.Orders().PlaceAsync(f.Draft(), f.T.AdminActor);

        Assert.False(result.Succeeded);
        await using var check = f.T.NewContext();
        Assert.Equal(0, await check.Orders.CountAsync());
    }

    // ================================================================ DetailAsync (FR37, FR17)

    [Fact(DisplayName = "TC-ORD-13: a dish soft-deleted after the order still appears on it, at the price paid (FR17, FR36)")]
    public async Task Soft_deleted_dish_stays_on_the_order()
    {
        await using var f = await Fixture.CreateAsync();
        var orderId = await f.PlaceAsync();

        // UC3 takes the dish off the menu. The global query filter on MENU_ITEM now hides it, and
        // with it the order line - unless the history query deliberately ignores the filter.
        f.Pho.IsDeleted = true;
        await f.T.Db.SaveChangesAsync();

        await using var fresh = f.T.NewContext();
        Assert.Equal(1, await fresh.MenuItems.CountAsync());                      // hidden from the menu
        Assert.Equal(2, await fresh.MenuItems.IgnoreQueryFilters().CountAsync()); // still in the table

        var detail = await f.T.Orders(fresh).DetailAsync(orderId, f.T.CustomerActor);

        Assert.NotNull(detail);
        Assert.Equal(2, detail!.Lines.Count);                                     // the line did not vanish
        var line = detail.Lines.Single(l => l.MenuItemId == f.Pho.Id);
        Assert.Equal("Pho Bo", line.Name);
        Assert.Equal(PhoPrice, line.UnitPrice);
        Assert.Equal(BaseTotal, detail.Breakdown.RoundedTotal);
        Assert.Equal(f.Hub.Id, detail.HubId);
    }

    [Fact(DisplayName = "TC-ORD-14: the detail shows the stored breakdown and the status timeline (FR36, FR37, FR47)")]
    public async Task Detail_reads_the_snapshot_and_the_history()
    {
        await using var f = await Fixture.CreateAsync();
        var orderId = await f.PlaceAsync();

        var detail = await f.T.Orders().DetailAsync(orderId, f.T.CustomerActor);

        Assert.NotNull(detail);
        Assert.Equal(DomainOrders.OrderStatus.Placed, detail!.Status);
        Assert.Equal(PaymentMethod.MoMo, detail.PaymentMethod);
        Assert.Equal("Pho Express Hub", detail.HubName);
        Assert.Equal(BaseTotal, detail.Breakdown.RoundedTotal);
        Assert.Equal(10_000m, detail.Breakdown.QuietDiscount);
        Assert.True(detail.CanEdit);      // FR38
        Assert.True(detail.CanCancel);    // FR39
        var entry = Assert.Single(detail.Timeline);
        Assert.Null(entry.From);
        Assert.Equal(DomainOrders.OrderStatus.Placed, entry.To);
        Assert.Equal("Test Customer", entry.Actor);
    }

    [Fact(DisplayName = "TC-ORD-15: one customer cannot open, change or cancel another customer's order (NFR4)")]
    public async Task A_customer_sees_only_their_own_orders()
    {
        await using var f = await Fixture.CreateAsync();
        await f.T.WithTouristAsync();
        var orderId = await f.PlaceAsync();

        var detail = await f.T.Orders().DetailAsync(orderId, f.T.TouristActor);
        var edit = await f.T.Orders().EditLinesAsync(orderId, [new CartLine(f.Pho.Id, 2)], f.T.TouristActor);
        var cancel = await f.T.Orders().CancelAsync(orderId, "not mine", f.T.TouristActor);
        var mine = await f.T.Orders().MineAsync(f.T.Tourist.Id);

        Assert.Null(detail);
        Assert.False(edit.Succeeded);
        Assert.False(cancel.Succeeded);
        Assert.Empty(mine);

        await using var check = f.T.NewContext();
        var order = await check.Orders.Include(o => o.Lines).SingleAsync(o => o.Id == orderId);
        Assert.Equal(DataEntities.OrderStatus.Placed, order.Status);   // nothing happened
        Assert.Equal(2, order.Lines.Count);
    }

    [Fact(DisplayName = "TC-ORD-16: my orders lists only mine, newest first, with the stored total (FR37)")]
    public async Task Mine_lists_my_orders_newest_first()
    {
        await using var f = await Fixture.CreateAsync();
        await f.PlaceAsync();
        f.T.Clock.Now = TestDb.Now.AddMinutes(30);
        var second = await f.PlaceAsync(f.Draft(PaymentMethod.CashOnDelivery));

        var rows = await f.T.Orders().MineAsync(f.T.Customer.Id);

        Assert.Equal(2, rows.Count);
        Assert.Equal(second, rows[0].Id);                             // newest first
        Assert.Equal(BaseTotal, rows[0].RoundedTotal);
        Assert.Equal(PaymentMethod.CashOnDelivery, rows[0].PaymentMethod);
        Assert.Equal(2, rows[0].LineCount);
        Assert.Equal(DomainOrders.OrderStatus.Placed, rows[0].Status);
        Assert.Equal("Pho Express Hub", rows[0].HubName);
    }

    // ================================================================ EditLinesAsync (FR38)

    [Fact(DisplayName = "TC-ORD-17: changing the items replaces the lines and re-prices the order and its snapshot (FR38)")]
    public async Task Edit_replaces_lines_and_reprices()
    {
        await using var f = await Fixture.CreateAsync();
        var orderId = await f.PlaceAsync();

        // Drop the Banh Mi, take two Pho instead: S = 120,000.
        var result = await f.T.Orders().EditLinesAsync(orderId, [new CartLine(f.Pho.Id, 2)], f.T.CustomerActor);

        Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(e => e.Message)));

        await using var check = f.T.NewContext();
        var order = await check.Orders.Include(o => o.Lines).Include(o => o.Snapshot).SingleAsync(o => o.Id == orderId);
        var line = Assert.Single(order.Lines);
        Assert.Equal((f.Pho.Id, 2, PhoPrice), (line.MenuItemId, line.Quantity, line.UnitPrice));
        Assert.Equal(1, await check.OrderLines.CountAsync(l => l.OrderId == orderId)); // the old rows are gone

        // 120,000 - 12,000 quiet = 108,000 food, + 15,000 delivery = 123,000.
        Assert.Equal(120_000m, order.Snapshot!.Subtotal);
        Assert.Equal(12_000m, order.Snapshot.QuietDiscount);
        Assert.Equal(123_000m, order.Snapshot.RoundedTotal);
        Assert.Equal(123_000m, order.RoundedTotal);   // the order and its snapshot agree
    }

    [Fact(DisplayName = "TC-ORD-18: re-pricing uses the conditions stored at placement, not today's load, weather or clock (BR17, FR38)")]
    public async Task Edit_reprices_from_the_snapshot_not_from_today()
    {
        await using var f = await Fixture.CreateAsync();
        var orderId = await f.PlaceAsync();

        // Everything the engine reads from the world now changes: the kitchen fills up past the
        // Quiet line, the city turns rainy, and the clock moves into the dinner rush.
        await f.T.OrdersAsync(f.Hub, DataEntities.OrderStatus.Confirmed, 40);   // 40 of 50 = 80%, not Quiet
        await f.T.SetRainAsync(true);
        f.T.Clock.Now = TestDb.Now.Date.AddHours(18);                           // inside the dinner window

        var result = await f.T.Orders().EditLinesAsync(orderId, [new CartLine(f.Pho.Id, 2)], f.T.CustomerActor);

        Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(e => e.Message)));

        await using var check = f.T.NewContext();
        var s = (await check.Orders.Include(o => o.Snapshot).SingleAsync(o => o.Id == orderId)).Snapshot!;
        // The snapshot's own conditions are untouched...
        Assert.Equal(0, s.ActiveOrdersAtHub);
        Assert.False(s.IsHeavyRain);
        Assert.Equal(TestDb.Now, s.PlacedAt);
        // ...so the new price keeps the Quiet discount and takes neither rain nor rush.
        Assert.Equal(12_000m, s.QuietDiscount);
        Assert.Equal(0m, s.RainSurcharge);
        Assert.Equal(0m, s.RushSurcharge);
        Assert.Equal(123_000m, s.RoundedTotal);
    }

    [Theory(DisplayName = "TC-ORD-19: items can only be changed while the order is still Placed (FR38)")]
    [InlineData(DataEntities.OrderStatus.Confirmed)]
    [InlineData(DataEntities.OrderStatus.Preparing)]
    [InlineData(DataEntities.OrderStatus.Ready)]
    [InlineData(DataEntities.OrderStatus.OutForDelivery)]
    [InlineData(DataEntities.OrderStatus.Delivered)]
    [InlineData(DataEntities.OrderStatus.Cancelled)]
    public async Task Edit_refused_once_the_kitchen_has_the_order(DataEntities.OrderStatus status)
    {
        await using var f = await Fixture.CreateAsync();
        var orderId = await f.PlaceAsync();
        (await f.T.Db.Orders.SingleAsync(o => o.Id == orderId)).Status = status;
        await f.T.Db.SaveChangesAsync();

        var result = await f.T.Orders().EditLinesAsync(orderId, [new CartLine(f.Pho.Id, 5)], f.T.CustomerActor);

        Assert.False(result.Succeeded);
        Assert.Contains("still Placed", result.Errors[0].Message);
        await using var check = f.T.NewContext();
        var order = await check.Orders.Include(o => o.Lines).SingleAsync(o => o.Id == orderId);
        Assert.Equal(2, order.Lines.Count);
        Assert.Equal(BaseTotal, order.RoundedTotal);
    }

    [Theory(DisplayName = "TC-ORD-20: a change that breaks a pricing rule is refused and nothing is saved (BR1, BR12, FR38)")]
    [InlineData("TC-ORD-20a", "empty")]
    [InlineData("TC-ORD-20b", "below-minimum")]
    [InlineData("TC-ORD-20c", "quantity-21")]
    public async Task Edit_refused_when_it_breaks_a_rule(string id, string scenario)
    {
        await using var f = await Fixture.CreateAsync();
        var orderId = await f.PlaceAsync();

        IReadOnlyList<CartLine> lines = scenario switch
        {
            "empty" => [],
            "below-minimum" => [new CartLine(f.BanhMi.Id, 1)],   // 40,000 < 50,000
            _ => [new CartLine(f.Pho.Id, 21)]                    // BR12 upper bound + 1
        };

        var result = await f.T.Orders().EditLinesAsync(orderId, lines, f.T.CustomerActor);

        Assert.False(result.Succeeded, id);
        await using var check = f.T.NewContext();
        var order = await check.Orders.Include(o => o.Lines).Include(o => o.Snapshot).SingleAsync(o => o.Id == orderId);
        Assert.Equal(2, order.Lines.Count);                      // the original cart is intact
        Assert.Equal(BaseTotal, order.RoundedTotal);
        Assert.Equal(BaseTotal, order.Snapshot!.RoundedTotal);
    }

    // ================================================================ CancelAsync (FR39, BR15, BR16)

    [Theory(DisplayName = "TC-ORD-21: a customer may cancel from Placed and Confirmed only; BR15 decides, not the view (FR39, FR46)")]
    [InlineData(DataEntities.OrderStatus.Placed, true)]
    [InlineData(DataEntities.OrderStatus.Confirmed, true)]
    [InlineData(DataEntities.OrderStatus.Preparing, false)]
    [InlineData(DataEntities.OrderStatus.Ready, false)]
    [InlineData(DataEntities.OrderStatus.OutForDelivery, false)]
    [InlineData(DataEntities.OrderStatus.Delivered, false)]
    public async Task Cancel_follows_the_state_machine(DataEntities.OrderStatus from, bool allowed)
    {
        await using var f = await Fixture.CreateAsync();
        var orderId = await f.PlaceAsync();
        (await f.T.Db.Orders.SingleAsync(o => o.Id == orderId)).Status = from;
        await f.T.Db.SaveChangesAsync();

        var result = await f.T.Orders().CancelAsync(orderId, "Changed my mind", f.T.CustomerActor);

        Assert.Equal(allowed, result.Succeeded);
        await using var check = f.T.NewContext();
        var order = await check.Orders.Include(o => o.History).SingleAsync(o => o.Id == orderId);

        if (allowed)
        {
            Assert.Equal(DataEntities.OrderStatus.Cancelled, order.Status);
            Assert.Equal("Changed my mind", order.CancelReason);
            // FR47: the row records where the order came from, not Cancelled -> Cancelled.
            var last = order.History.OrderBy(h => h.Id).Last();
            Assert.Equal(from, last.FromStatus);
            Assert.Equal(DataEntities.OrderStatus.Cancelled, last.ToStatus);
            Assert.Equal("Changed my mind", last.Reason);
        }
        else
        {
            Assert.Equal(from, order.Status);           // unchanged
            Assert.Null(order.CancelReason);
            Assert.Single(order.History);               // no row was appended
        }
    }

    [Fact(DisplayName = "TC-ORD-22: cancelling an order paid online refunds it in full, once (BR16, FR39)")]
    public async Task Cancel_refunds_an_online_payment_in_full()
    {
        await using var f = await Fixture.CreateAsync();
        var orderId = await f.PlaceAsync();

        Assert.True((await f.T.Orders().CancelAsync(orderId, null, f.T.CustomerActor)).Succeeded);

        await using var check = f.T.NewContext();
        var payments = await check.Payments.Where(p => p.OrderId == orderId).OrderBy(p => p.Id).ToListAsync();
        Assert.Equal(2, payments.Count);
        // NFR7: the charge row stays, so R1 can still see what was taken and what was given back.
        Assert.Equal(DataEntities.PaymentKind.Charge, payments[0].Kind);
        Assert.Equal(DataEntities.PaymentStatus.Paid, payments[0].Status);
        var refund = payments[1];
        Assert.Equal(DataEntities.PaymentKind.Refund, refund.Kind);
        Assert.Equal(DataEntities.PaymentStatus.Refunded, refund.Status);
        Assert.Equal(BaseTotal, refund.Amount);                      // in full, not partial
        Assert.Equal(DataEntities.PaymentMethod.MoMo, refund.Method); // back the way it came

        // A second cancel is refused by BR15, so a double refund is impossible.
        Assert.False((await f.T.Orders().CancelAsync(orderId, null, f.T.CustomerActor)).Succeeded);
        await using var again = f.T.NewContext();
        Assert.Equal(2, await again.Payments.CountAsync(p => p.OrderId == orderId));
    }

    [Fact(DisplayName = "TC-ORD-23: cancelling a cash order refunds nothing, because nothing was taken (BR16, FR39)")]
    public async Task Cancel_of_a_cash_order_refunds_nothing()
    {
        await using var f = await Fixture.CreateAsync();
        var orderId = await f.PlaceAsync(f.Draft(PaymentMethod.CashOnDelivery));

        Assert.True((await f.T.Orders().CancelAsync(orderId, null, f.T.CustomerActor)).Succeeded);

        await using var check = f.T.NewContext();
        var payment = Assert.Single(await check.Payments.Where(p => p.OrderId == orderId).ToListAsync());
        Assert.Equal(DataEntities.PaymentKind.Charge, payment.Kind);
        Assert.Equal(DataEntities.PaymentStatus.Pending, payment.Status);   // no refund row at all
        Assert.Equal(DataEntities.OrderStatus.Cancelled, (await check.Orders.SingleAsync(o => o.Id == orderId)).Status);
    }

    [Fact(DisplayName = "TC-ORD-24: a cancelled order leaves the kitchen load, and the hub's other orders are untouched (BR8, FR9)")]
    public async Task Cancelling_frees_the_kitchen()
    {
        await using var f = await Fixture.CreateAsync(capacity: 10);
        await f.T.OrdersAsync(f.Hub, DataEntities.OrderStatus.Confirmed, 2);   // 2 of 10 = 20%
        var orderId = await f.PlaceAsync();
        (await f.T.Db.Orders.SingleAsync(o => o.Id == orderId)).Status = DataEntities.OrderStatus.Confirmed;
        await f.T.Db.SaveChangesAsync();

        await using var before = f.T.NewContext();
        Assert.Equal(30.0m, (await f.T.Load(before).GetLoadAsync(f.Hub.Id)).Percent);   // 3 of 10

        Assert.True((await f.T.Orders().CancelAsync(orderId, null, f.T.CustomerActor)).Succeeded);

        await using var after = f.T.NewContext();
        Assert.Equal(20.0m, (await f.T.Load(after).GetLoadAsync(f.Hub.Id)).Percent);    // back to 2 of 10
        Assert.Equal(2, await after.Orders.CountAsync(o => o.Status == DataEntities.OrderStatus.Confirmed));
    }
}

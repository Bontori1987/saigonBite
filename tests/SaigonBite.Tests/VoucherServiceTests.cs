// ---------------------------------------------------------------------------
// Version  : 1.0  (30 Nov 2026, M1 (Hua Thuc Nhi))
// Created  : Integration tests for UC4 Manage Vouchers (FR19, FR20) and for
//            the BR9 and BR17 behaviour that only shows up once a database is
//            involved.
//
//            Three layers already exist and are not repeated here:
//              - VoucherValidator, unit-tested as T-54..T-62, decides whether a
//                voucher may exist at all.
//              - PricingEngine step (3), unit-tested as T-25..T-29 and
//                T-50..T-53, computes V.
//              - OrderService TC-ORD-03 and TC-ORD-04 prove a code resolves and
//                that V is taken on (S - Q).
//            What is left, and what this file covers, is everything that needs
//            the real schema: the filtered unique index that frees a code again
//            after a soft delete, the global query filter that hides a deleted
//            voucher from FR20 but not from the Admin list, the EP/BVA
//            boundaries of BR9 measured end to end through OrderService, and
//            the four PRICE_SNAPSHOT columns that make BR17 hold when an admin
//            edits a voucher after the order was placed.
// ---------------------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using SaigonBite.Business.Common;
using SaigonBite.Business.Orders;
using SaigonBite.Business.Vouchers;
using SaigonBite.Domain.Pricing;
using DataEntities = SaigonBite.Data.Entities;

// Domain.Pricing has a VoucherInput too - the terms the engine prices with. This file only ever
// builds the admin form, so the simple name is pinned to that one rather than qualified 20 times.
using VoucherInput = SaigonBite.Business.Vouchers.VoucherInput;

namespace SaigonBite.Tests;

/// <summary>
/// UC4: FR19 admin CRUD with soft delete, FR20 applying a code at checkout, and the BR9 / BR17
/// guards around them.
/// </summary>
public class VoucherServiceTests
{
    // The baseline is OrderServiceTests' fixture, so the numbers can be stated once:
    //
    //   Pho Bo 60,000 + Banh Mi 40,000           S  = 100,000
    //   hub load 0 of 50 -> Quiet, 10% of S      Q  =  10,000   (BR7)
    //   basis BR9 computes V on                  S-Q=  90,000
    //   address and hub share a pin, 0.00 km     D  =  15,000   (BR3 band 1)
    //   20 Nov 2026 14:00, outside both windows  R  =  R2 = 0   (BR4, BR5)
    //   with no voucher                          raw= 105,000
    private const decimal PhoPrice = 60_000m, BanhMiPrice = 40_000m;
    private const decimal S = 100_000m, Q = 10_000m, Basis = S - Q, Delivery = 15_000m;
    private const decimal NoVoucherTotal = S - Q + Delivery;   // 105,000

    private sealed class Fixture : IAsyncDisposable
    {
        public TestDb T = null!;
        public DataEntities.Hub Hub = null!;
        public DataEntities.Brand Brand = null!;
        public DataEntities.MenuItem Pho = null!, BanhMi = null!;

        public static async Task<Fixture> CreateAsync()
        {
            var t = await (await TestDb.CreateAsync()).WithPeopleAsync();
            var brand = await t.BrandAsync();
            var f = new Fixture { T = t, Brand = brand, Hub = await t.HubAsync("Pho Express Hub", 50, brand) };
            f.Pho = await t.MenuItemAsync(brand, "Pho Bo", PhoPrice);
            f.BanhMi = await t.MenuItemAsync(brand, "Banh Mi", BanhMiPrice);
            return f;
        }

        /// <summary>One of each dish unless told otherwise, paid by MoMo so BR14 stays out of the way.</summary>
        public OrderDraft Draft(string? voucher = null, int qty = 1, PaymentMethod method = PaymentMethod.MoMo) => new()
        {
            HubId = Hub.Id,
            AddressId = T.Customer.Addresses[0].Id,
            Lines = { new CartLine(Pho.Id, qty), new CartLine(BanhMi.Id, qty) },
            VoucherCode = voucher,
            PaymentMethod = method
        };

        public async Task<OrderQuote> QuoteAsync(string? voucher = null, int qty = 1)
        {
            var r = await T.Orders().QuoteAsync(Draft(voucher, qty), T.CustomerActor);
            Assert.True(r.Succeeded, string.Join("; ", r.Errors.Select(e => e.Message)));
            return r.Value!;
        }

        public async Task<int> PlaceAsync(string? voucher = null, int qty = 1)
        {
            var r = await T.Orders().PlaceAsync(Draft(voucher, qty), T.CustomerActor);
            Assert.True(r.Succeeded, string.Join("; ", r.Errors.Select(e => e.Message)));
            return r.Value;
        }

        public ValueTask DisposeAsync() => T.DisposeAsync();
    }

    /// <summary>A filled-in create form. Every field a string, as the real form posts it.</summary>
    private static VoucherInput Form(
        string code = "SAIGON10",
        DataEntities.VoucherType type = DataEntities.VoucherType.Percent,
        string? value = "10",
        string? maxDiscount = "30000",
        string? minSubtotal = "0",
        int fromDays = -7, int toDays = 7, bool active = true)
    {
        var today = DateOnly.FromDateTime(TestDb.Now);
        return new VoucherInput
        {
            Code = code, Type = type, Value = value, MaxDiscount = maxDiscount, MinSubtotal = minSubtotal,
            ValidFrom = today.AddDays(fromDays), ValidTo = today.AddDays(toDays), IsActive = active
        };
    }

    // ================================================================ FR19 create

    [Fact(DisplayName = "TC-VCH-01: creating a voucher writes the row and one audit entry in the same transaction (FR19, NFR7)")]
    public async Task Create_writes_the_row_and_an_audit_entry()
    {
        await using var t = await (await TestDb.CreateAsync()).WithPeopleAsync();

        var result = await t.Vouchers().CreateAsync(
            Form("saigon10", minSubtotal: "100,000"), t.AdminActor);

        Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(e => e.Message)));

        await using var check = t.NewContext();
        var v = await check.Vouchers.SingleAsync();
        Assert.Equal("SAIGON10", v.Code);                 // upper-cased on the way in
        Assert.Equal(10m, v.Value);
        Assert.Equal(30_000m, v.MaxDiscount);
        Assert.Equal(100_000m, v.MinSubtotal);            // "100,000" parsed, separator stripped
        Assert.True(v.IsActive);
        Assert.False(v.IsDeleted);
        Assert.Null(v.DeletedAt);

        var audit = await check.AuditLogs.SingleAsync();
        Assert.Equal("Voucher", audit.Entity);
        Assert.Equal("Create", audit.Action);
        Assert.Equal(v.Id.ToString(), audit.EntityId);
    }

    [Theory(DisplayName = "TC-VCH-02: the money boxes accept the separators a human types, and refuse what is not a number (FR19)")]
    [InlineData("TC-VCH-02a", "30000", 30_000)]
    [InlineData("TC-VCH-02b", "30,000", 30_000)]
    [InlineData("TC-VCH-02c", "30 000", 30_000)]
    public async Task Money_boxes_accept_separators(string id, string typed, decimal expected)
    {
        await using var t = await (await TestDb.CreateAsync()).WithPeopleAsync();

        var result = await t.Vouchers().CreateAsync(Form(maxDiscount: typed), t.AdminActor);

        Assert.True(result.Succeeded, id);
        Assert.Equal(expected, (await t.NewContext().Vouchers.SingleAsync()).MaxDiscount);
    }

    [Theory(DisplayName = "TC-VCH-03: a FR19 rule rejects on the field that caused it, and nothing is written (FR19, NFR7)")]
    [InlineData("TC-VCH-03a", "", "10", "30000", nameof(VoucherInput.Code))]            // empty code
    [InlineData("TC-VCH-03b", "SAI GON", "10", "30000", nameof(VoucherInput.Code))]     // a code must be typeable
    [InlineData("TC-VCH-03c", "OK", "abc", "30000", nameof(VoucherInput.Value))]        // not a number
    [InlineData("TC-VCH-03d", "OK", "0", "30000", nameof(VoucherInput.Value))]          // percent below 1
    [InlineData("TC-VCH-03e", "OK", "101", "30000", nameof(VoucherInput.Value))]        // percent above 100
    [InlineData("TC-VCH-03f", "OK", "10", "", nameof(VoucherInput.MaxDiscount))]        // percent with no cap
    public async Task A_rejected_form_writes_nothing(string id, string code, string value, string cap, string field)
    {
        await using var t = await (await TestDb.CreateAsync()).WithPeopleAsync();

        var result = await t.Vouchers().CreateAsync(Form(code, value: value, maxDiscount: cap), t.AdminActor);

        Assert.False(result.Succeeded, id);
        Assert.Equal(field, result.Errors[0].Field);

        await using var check = t.NewContext();
        Assert.Equal(0, await check.Vouchers.IgnoreQueryFilters().CountAsync());
        Assert.Equal(0, await check.AuditLogs.CountAsync());        // a refusal is not an audit event
    }

    [Theory(DisplayName = "TC-VCH-04: the valid-from / valid-to window may be one day but must not run backwards (FR19 BVA)")]
    [InlineData("TC-VCH-04a", 0, -1, false)]   // ValidTo one day before ValidFrom
    [InlineData("TC-VCH-04b", 0, 0, true)]     // the same day: a one-day voucher is legal
    [InlineData("TC-VCH-04c", 0, 1, true)]
    public async Task The_window_must_not_run_backwards(string id, int fromDays, int toDays, bool expected)
    {
        await using var t = await (await TestDb.CreateAsync()).WithPeopleAsync();

        var result = await t.Vouchers().CreateAsync(Form(fromDays: fromDays, toDays: toDays), t.AdminActor);

        Assert.Equal(expected, result.Succeeded);
        if (!expected) Assert.Equal(nameof(VoucherInput.ValidTo), result.Errors[0].Field);
    }

    [Fact(DisplayName = "TC-VCH-05: a duplicate code is refused whatever case it is typed in (FR19)")]
    public async Task A_duplicate_code_is_refused_case_insensitively()
    {
        await using var t = await (await TestDb.CreateAsync()).WithPeopleAsync();
        Assert.True((await t.Vouchers().CreateAsync(Form("SAIGON10"), t.AdminActor)).Succeeded);

        var result = await t.Vouchers().CreateAsync(Form("saigon10"), t.AdminActor);

        Assert.False(result.Succeeded);
        Assert.Equal(nameof(VoucherInput.Code), result.Errors[0].Field);
        Assert.Equal(1, await t.NewContext().Vouchers.CountAsync());
    }

    // ================================================================ FR19 update and soft delete

    [Fact(DisplayName = "TC-VCH-06: editing a voucher records what changed, and a voucher may keep its own code (FR19, NFR7)")]
    public async Task Editing_records_before_and_after()
    {
        await using var t = await (await TestDb.CreateAsync()).WithPeopleAsync();
        var id = (await t.Vouchers().CreateAsync(Form("SAIGON10"), t.AdminActor)).Value;

        // The same code, so the uniqueness check has to exclude the row being edited.
        var result = await t.Vouchers().UpdateAsync(id, Form("SAIGON10", value: "15", maxDiscount: "40000"), t.AdminActor);

        Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(e => e.Message)));

        await using var check = t.NewContext();
        var v = await check.Vouchers.SingleAsync();
        Assert.Equal(15m, v.Value);
        Assert.Equal(40_000m, v.MaxDiscount);

        var audit = await check.AuditLogs.SingleAsync(a => a.Action == "Update");
        Assert.Contains("30000", audit.OldValue!);     // the cap before the edit
        Assert.Contains("40000", audit.NewValue!);     // and after it
    }

    [Fact(DisplayName = "TC-VCH-07: a soft delete keeps the row, hides it from FR20 and moves it to the Admin's Deleted tab (FR19)")]
    public async Task A_soft_delete_keeps_the_row_but_hides_it()
    {
        await using var f = await Fixture.CreateAsync();
        var vouchers = f.T.Vouchers();
        var id = (await vouchers.CreateAsync(Form("SAIGON10"), f.T.AdminActor)).Value;

        Assert.True((await vouchers.DeleteAsync(id, f.T.AdminActor)).Succeeded);

        await using var check = f.T.NewContext();

        // The row survives. BR17 depends on that: an order that used it keeps its discount.
        var raw = await check.Vouchers.IgnoreQueryFilters().SingleAsync();
        Assert.True(raw.IsDeleted);
        Assert.Equal(TestDb.Now, raw.DeletedAt);

        // The global query filter hides it from every ordinary read, which is what makes FR20 say
        // "no voucher with that code" rather than "no longer active" (UC4 A4 wording).
        Assert.Equal(0, await check.Vouchers.CountAsync());

        var page = await vouchers.ListAsync(null, VoucherListFilter.Live);
        Assert.Empty(page.Items);
        Assert.Equal(0, page.LiveCount);
        Assert.Equal(1, page.DeletedCount);

        var deleted = await vouchers.ListAsync(null, VoucherListFilter.Deleted);
        Assert.Equal("SAIGON10", deleted.Items.Single().Code);
        Assert.Equal(VoucherState.Deleted, deleted.Items.Single().State);

        // FR20 can no longer resolve the code at all.
        var quote = await f.QuoteAsync("SAIGON10");
        Assert.Equal("No voucher with that code.", quote.VoucherIgnoredReason);
        Assert.Equal(0m, quote.Breakdown.VoucherDiscount);
    }

    [Fact(DisplayName = "TC-VCH-08: a deleted code is free to use again, because the unique index is filtered on IsDeleted (FR19)")]
    public async Task A_deleted_code_can_be_reused()
    {
        await using var t = await (await TestDb.CreateAsync()).WithPeopleAsync();
        var vouchers = t.Vouchers();
        var first = (await vouchers.CreateAsync(Form("SAIGON10"), t.AdminActor)).Value;
        Assert.True((await vouchers.DeleteAsync(first, t.AdminActor)).Succeeded);

        // This is the test that needs a real database: an unfiltered unique index would raise a
        // DbUpdateException here, and an in-memory provider would not notice either way.
        var second = await vouchers.CreateAsync(Form("SAIGON10"), t.AdminActor);

        Assert.True(second.Succeeded, string.Join("; ", second.Errors.Select(e => e.Message)));
        Assert.NotEqual(first, second.Value);

        await using var check = t.NewContext();
        Assert.Equal(2, await check.Vouchers.IgnoreQueryFilters().CountAsync(v => v.Code == "SAIGON10"));
        Assert.Equal(1, await check.Vouchers.CountAsync(v => v.Code == "SAIGON10"));   // only the live one
    }

    [Fact(DisplayName = "TC-VCH-09: a voucher orders already used is still deleted, and those orders keep their discount (FR19, BR17)")]
    public async Task Deleting_a_used_voucher_is_allowed_and_changes_no_order()
    {
        await using var f = await Fixture.CreateAsync();
        var vouchers = f.T.Vouchers();
        var id = (await vouchers.CreateAsync(Form("SAIGON10"), f.T.AdminActor)).Value;
        var orderId = await f.PlaceAsync("SAIGON10");

        // Unlike a hub, a voucher is never refused a delete: it has no unfinished work.
        Assert.True((await vouchers.DeleteAsync(id, f.T.AdminActor)).Succeeded);

        await using var check = f.T.NewContext();
        var snapshot = await check.PriceSnapshots.SingleAsync(s => s.OrderId == orderId);
        Assert.Equal(9_000m, snapshot.VoucherDiscount);          // 10% of (S - Q) = 9,000
        Assert.Equal(id, (await check.Orders.SingleAsync(o => o.Id == orderId)).VoucherId);

        // The detail screen reports what was charged, read from the snapshot, not from the voucher.
        var detail = await vouchers.GetDetailAsync(id);
        Assert.Equal(1, detail!.TimesUsed);
        Assert.Equal(9_000m, detail.TotalDiscountGiven);
    }

    [Fact(DisplayName = "TC-VCH-10: a deleted voucher cannot be opened for editing or deleted twice (FR19)")]
    public async Task A_deleted_voucher_is_not_editable()
    {
        await using var t = await (await TestDb.CreateAsync()).WithPeopleAsync();
        var vouchers = t.Vouchers();
        var id = (await vouchers.CreateAsync(Form("SAIGON10"), t.AdminActor)).Value;
        Assert.True((await vouchers.DeleteAsync(id, t.AdminActor)).Succeeded);

        Assert.Null(await vouchers.GetInputAsync(id));
        Assert.False((await vouchers.UpdateAsync(id, Form("SAIGON10"), t.AdminActor)).Succeeded);
        Assert.False((await vouchers.DeleteAsync(id, t.AdminActor)).Succeeded);

        // The Admin can still read it, which is what the Deleted tab links to.
        Assert.NotNull(await vouchers.GetDetailAsync(id));
    }

    [Theory(DisplayName = "TC-VCH-11: the badge the Admin reads is worked out from the two flags and today's date (FR19)")]
    [InlineData("TC-VCH-11a", true, -7, 7, VoucherState.Usable)]
    [InlineData("TC-VCH-11b", false, -7, 7, VoucherState.Paused)]      // switched off, still exists
    [InlineData("TC-VCH-11c", true, 1, 30, VoucherState.Scheduled)]    // window has not opened
    [InlineData("TC-VCH-11d", true, -30, -1, VoucherState.Expired)]    // window has closed
    public async Task The_state_badge_reads_the_flags_and_the_date(
        string id, bool active, int fromDays, int toDays, VoucherState expected)
    {
        await using var t = await (await TestDb.CreateAsync()).WithPeopleAsync();
        await t.Vouchers().CreateAsync(Form(fromDays: fromDays, toDays: toDays, active: active), t.AdminActor);

        var page = await t.Vouchers().ListAsync(null, VoucherListFilter.Live);

        Assert.Equal(expected, page.Items.Single().State);
        Assert.True(page.Items.Single().State != VoucherState.Deleted, id);
    }

    // ================================================================ BR9 — EP / BVA through FR20

    [Theory(DisplayName = "TC-VCH-12: BR9 measures MinSubtotal against S, not against (S - Q) and not against F (BR9 BVA)")]
    [InlineData("TC-VCH-12a", 100_001, 0)]       // S + 1  -> below the minimum, no discount
    [InlineData("TC-VCH-12b", 100_000, 9_000)]   // S      -> exactly on the minimum, applies
    [InlineData("TC-VCH-12c", 99_999, 9_000)]    // S - 1  -> applies
    [InlineData("TC-VCH-12d", 95_000, 9_000)]    // between (S - Q) and S: the discriminating case.
                                                 // S = 100,000 clears it; (S - Q) = 90,000 would not.
    public async Task MinSubtotal_is_checked_against_the_items_subtotal(string id, int minSubtotal, decimal expectedV)
    {
        await using var f = await Fixture.CreateAsync();
        await f.T.VoucherAsync("MINTEST", DataEntities.VoucherType.Percent, 10m,
                               maxDiscount: 50_000m, minSubtotal: minSubtotal);

        var quote = await f.QuoteAsync("MINTEST");

        Assert.Equal(expectedV, quote.Breakdown.VoucherDiscount);
        Assert.Equal(S, quote.Breakdown.Subtotal);
        Assert.Equal(Q, quote.Breakdown.QuietDiscount);

        // BR9 ignores rather than refuses, so the order still prices either way (UC1 A4).
        if (expectedV == 0) Assert.Equal(NoVoucherTotal, quote.Breakdown.RoundedTotal);
        Assert.True(quote.Breakdown.FoodTotal == S - Q - expectedV, id);
    }

    [Theory(DisplayName = "TC-VCH-13: a percentage discount is clamped by MaxDiscount, on the (S - Q) basis (BR9 BVA)")]
    [InlineData("TC-VCH-13a", 10_000, 9_000)]    // cap above the percentage  -> the percentage wins
    [InlineData("TC-VCH-13b", 9_000, 9_000)]     // cap exactly on it         -> same either way
    [InlineData("TC-VCH-13c", 5_000, 5_000)]     // cap below it              -> the cap wins
    public async Task A_percentage_is_clamped_by_its_cap(string id, int cap, decimal expectedV)
    {
        await using var f = await Fixture.CreateAsync();
        await f.T.VoucherAsync("CAPTEST", DataEntities.VoucherType.Percent, 10m, maxDiscount: cap);

        var quote = await f.QuoteAsync("CAPTEST");

        Assert.Equal(expectedV, quote.Breakdown.VoucherDiscount);
        Assert.Equal(Basis - expectedV, quote.Breakdown.FoodTotal);
        Assert.Equal(Basis - expectedV + Delivery, quote.Breakdown.RoundedTotal);
        Assert.True(expectedV <= cap, id);
    }

    [Theory(DisplayName = "TC-VCH-14: a fixed discount never exceeds (S - Q), so the food total reaches 0 but never goes negative (BR9 BVA)")]
    [InlineData("TC-VCH-14a", 50_000, 50_000)]   // below the basis
    [InlineData("TC-VCH-14b", 90_000, 90_000)]   // exactly the basis -> F = 0
    [InlineData("TC-VCH-14c", 120_000, 90_000)]  // above the basis   -> clamped, F = 0, not negative
    public async Task A_fixed_amount_is_clamped_to_the_basis(string id, int value, decimal expectedV)
    {
        await using var f = await Fixture.CreateAsync();
        await f.T.VoucherAsync("FIXTEST", DataEntities.VoucherType.Fixed, value);

        var quote = await f.QuoteAsync("FIXTEST");

        Assert.Equal(expectedV, quote.Breakdown.VoucherDiscount);
        Assert.Equal(Basis - expectedV, quote.Breakdown.FoodTotal);
        Assert.True(quote.Breakdown.FoodTotal >= 0m, id);

        // The delivery fee is charged on its own and is not touched by the voucher.
        Assert.Equal(Delivery, quote.Breakdown.DeliveryFee);
    }

    [Theory(DisplayName = "TC-VCH-15: the validity window is inclusive at both ends (BR9 BVA, A-14)")]
    [InlineData("TC-VCH-15a", 1, 30, 0)]        // starts tomorrow        -> ignored
    [InlineData("TC-VCH-15b", 0, 30, 9_000)]    // starts today           -> applies
    [InlineData("TC-VCH-15c", -30, 0, 9_000)]   // last day is today      -> applies
    [InlineData("TC-VCH-15d", -30, -1, 0)]      // ended yesterday        -> ignored
    public async Task The_validity_window_is_inclusive(string id, int fromDays, int toDays, decimal expectedV)
    {
        await using var f = await Fixture.CreateAsync();
        await f.T.VoucherAsync("DATETEST", DataEntities.VoucherType.Percent, 10m, maxDiscount: 50_000m,
                               validFromDays: fromDays, validToDays: toDays);

        var quote = await f.QuoteAsync("DATETEST");

        Assert.Equal(expectedV, quote.Breakdown.VoucherDiscount);
        if (expectedV == 0)
            Assert.Equal("That voucher is outside its validity dates.", quote.VoucherIgnoredReason);
        else
            Assert.Null(quote.VoucherIgnoredReason);
        Assert.True(true, id);
    }

    [Fact(DisplayName = "TC-VCH-16: a switched-off voucher is found and named, which is not the same answer as an unknown code (BR9, FR20)")]
    public async Task A_paused_voucher_and_an_unknown_code_give_different_answers()
    {
        await using var f = await Fixture.CreateAsync();
        await f.T.VoucherAsync("PAUSED15", DataEntities.VoucherType.Percent, 15m, active: false);

        // This is the whole reason IsActive and IsDeleted are two columns: one of them has to leave
        // the row findable so the customer can be told the voucher exists but is off.
        Assert.Equal("That voucher is no longer active.", (await f.QuoteAsync("PAUSED15")).VoucherIgnoredReason);
        Assert.Equal("No voucher with that code.", (await f.QuoteAsync("NOSUCHTHING")).VoucherIgnoredReason);
    }

    [Fact(DisplayName = "TC-VCH-17: BR6 waives the delivery fee on S, and a voucher cannot take the order back below the threshold (BR6, BR9)")]
    public async Task A_voucher_cannot_undo_the_free_delivery_waiver()
    {
        await using var f = await Fixture.CreateAsync();
        // 3 of each dish: S = 300,000, exactly on the BR6 threshold.
        await f.T.VoucherAsync("BIGCUT", DataEntities.VoucherType.Fixed, 100_000m);

        var quote = await f.QuoteAsync("BIGCUT", qty: 3);

        Assert.Equal(PricingPolicy.FreeDeliveryFrom, quote.Breakdown.Subtotal);
        Assert.Equal(30_000m, quote.Breakdown.QuietDiscount);
        Assert.Equal(100_000m, quote.Breakdown.VoucherDiscount);
        Assert.Equal(170_000m, quote.Breakdown.FoodTotal);

        // F is 170,000, well under the 300,000 threshold, yet delivery stays waived because BR6
        // tests S. Reading it off F would have charged this order 15,000 it does not owe.
        Assert.Equal(0m, quote.Breakdown.DeliveryFee);
        Assert.Equal(0m, quote.Breakdown.RushSurcharge);
        Assert.Equal(170_000m, quote.Breakdown.RoundedTotal);
    }

    // ================================================================ BR17 — the voucher terms in the snapshot

    [Fact(DisplayName = "TC-VCH-18: placing an order freezes the voucher's four terms in its price snapshot (BR17, FR36)")]
    public async Task Placing_freezes_the_voucher_terms()
    {
        await using var f = await Fixture.CreateAsync();
        await f.T.VoucherAsync("SAIGON10", DataEntities.VoucherType.Percent, 10m,
                               maxDiscount: 30_000m, minSubtotal: 50_000m);

        var orderId = await f.PlaceAsync("SAIGON10");

        await using var check = f.T.NewContext();
        var s = await check.PriceSnapshots.SingleAsync(x => x.OrderId == orderId);
        Assert.Equal(DataEntities.VoucherType.Percent, s.VoucherType);
        Assert.Equal(10m, s.VoucherValue);
        Assert.Equal(30_000m, s.VoucherMaxDiscount);
        Assert.Equal(50_000m, s.VoucherMinSubtotal);
        Assert.Equal(9_000m, s.VoucherDiscount);
    }

    [Fact(DisplayName = "TC-VCH-19: an order with no voucher leaves the four snapshot columns null (BR17)")]
    public async Task An_order_without_a_voucher_stores_no_terms()
    {
        await using var f = await Fixture.CreateAsync();

        var orderId = await f.PlaceAsync();

        await using var check = f.T.NewContext();
        var s = await check.PriceSnapshots.SingleAsync(x => x.OrderId == orderId);
        Assert.Null(s.VoucherType);
        Assert.Null(s.VoucherValue);
        Assert.Null(s.VoucherMaxDiscount);
        Assert.Null(s.VoucherMinSubtotal);
        Assert.Equal(0m, s.VoucherDiscount);
    }

    [Fact(DisplayName = "TC-VCH-20: changing the items re-prices the voucher from the snapshot, not from the voucher as it is today (BR17, FR38)")]
    public async Task An_edit_re_prices_from_the_frozen_terms()
    {
        await using var f = await Fixture.CreateAsync();
        var vouchers = f.T.Vouchers();
        var id = (await vouchers.CreateAsync(
            Form("SAIGON10", value: "10", maxDiscount: "30000"), f.T.AdminActor)).Value;

        var orderId = await f.PlaceAsync("SAIGON10");
        Assert.Equal(9_000m, (await f.T.NewContext().PriceSnapshots.SingleAsync(x => x.OrderId == orderId)).VoucherDiscount);

        // The admin now guts the voucher and switches it off. Nothing about an order already placed
        // may move because of this.
        Assert.True((await vouchers.UpdateAsync(id,
            Form("SAIGON10", value: "1", maxDiscount: "1000", active: false), f.T.AdminActor)).Succeeded);

        // Two of each dish: S = 200,000, Q = 20,000, basis = 180,000.
        var edit = await f.T.Orders().EditLinesAsync(
            orderId, [new CartLine(f.Pho.Id, 2), new CartLine(f.BanhMi.Id, 2)], f.T.CustomerActor);
        Assert.True(edit.Succeeded, string.Join("; ", edit.Errors.Select(e => e.Message)));

        await using var check = f.T.NewContext();
        var s = await check.PriceSnapshots.SingleAsync(x => x.OrderId == orderId);

        // 10% of 180,000 = 18,000, under the frozen 30,000 cap. Reading the voucher row instead
        // would have produced 0 (it is switched off) or 1,000 (the new cap).
        Assert.Equal(200_000m, s.Subtotal);
        Assert.Equal(18_000m, s.VoucherDiscount);
        Assert.Equal(162_000m, s.FoodTotal);

        // The frozen terms are still the ones on the order, unchanged by the edit.
        Assert.Equal(10m, s.VoucherValue);
        Assert.Equal(30_000m, s.VoucherMaxDiscount);
    }

    [Fact(DisplayName = "TC-VCH-21: an edit still re-prices from the frozen terms after the voucher has been gutted and soft-deleted (BR17, FR19)")]
    public async Task An_edit_survives_the_voucher_being_deleted()
    {
        await using var f = await Fixture.CreateAsync();
        var vouchers = f.T.Vouchers();
        var id = (await vouchers.CreateAsync(
            Form("SAIGON10", value: "10", maxDiscount: "30000"), f.T.AdminActor)).Value;
        var orderId = await f.PlaceAsync("SAIGON10");

        // The terms are changed before the delete, not only after it. Deleting alone would not tell
        // the two implementations apart: the fallback query ignores the soft-delete filter, so it
        // would still find this row and still read 10% off it. Gutting the terms first is what makes
        // the snapshot the only source that can produce the right answer.
        Assert.True((await vouchers.UpdateAsync(id,
            Form("SAIGON10", value: "1", maxDiscount: "1000", active: false), f.T.AdminActor)).Succeeded);
        Assert.True((await vouchers.DeleteAsync(id, f.T.AdminActor)).Succeeded);

        var edit = await f.T.Orders().EditLinesAsync(
            orderId, [new CartLine(f.Pho.Id, 2), new CartLine(f.BanhMi.Id, 2)], f.T.CustomerActor);

        Assert.True(edit.Succeeded, string.Join("; ", edit.Errors.Select(e => e.Message)));
        var s = await f.T.NewContext().PriceSnapshots.SingleAsync(x => x.OrderId == orderId);

        // 10% of 180,000 under the frozen 30,000 cap. The gutted row would have given 1,000.
        Assert.Equal(18_000m, s.VoucherDiscount);
        Assert.Equal(10m, s.VoucherValue);
    }

    [Fact(DisplayName = "TC-VCH-22: an order placed before the snapshot columns existed falls back to the voucher row and keeps its discount (BR17)")]
    public async Task A_pre_migration_order_falls_back_to_the_voucher_row()
    {
        await using var f = await Fixture.CreateAsync();
        var vouchers = f.T.Vouchers();
        var id = (await vouchers.CreateAsync(Form("SAIGON10"), f.T.AdminActor)).Value;
        var orderId = await f.PlaceAsync("SAIGON10");

        // Recreate the shape of an order placed before AddVoucherSoftDelete: VoucherId is set, the
        // four snapshot columns are NULL. No order in the development database looks like this, so
        // the only honest way to cover the fallback is to build it.
        await using (var blank = f.T.NewContext())
        {
            await blank.Database.ExecuteSqlRawAsync(
                "UPDATE PRICE_SNAPSHOT SET VoucherType = NULL, VoucherValue = NULL, " +
                "VoucherMaxDiscount = NULL, VoucherMinSubtotal = NULL WHERE OrderId = {0}", orderId);
        }

        // And soft-delete the voucher, so the fallback query has to ignore the global filter to
        // find it at all.
        Assert.True((await vouchers.DeleteAsync(id, f.T.AdminActor)).Succeeded);

        var edit = await f.T.Orders().EditLinesAsync(
            orderId, [new CartLine(f.Pho.Id, 2), new CartLine(f.BanhMi.Id, 2)], f.T.CustomerActor);

        Assert.True(edit.Succeeded, string.Join("; ", edit.Errors.Select(e => e.Message)));

        await using var check = f.T.NewContext();
        var s = await check.PriceSnapshots.SingleAsync(x => x.OrderId == orderId);

        // 10% of 180,000 = 18,000. Without the fallback this order would have silently dropped to 0
        // on its first edit, which is the regression this test exists to catch.
        Assert.Equal(18_000m, s.VoucherDiscount);
        Assert.Equal(162_000m, s.FoodTotal);
    }

    [Fact(DisplayName = "TC-VCH-23: a voucher whose minimum the edited cart no longer clears stops discounting, measured on the new S (BR9, BR17)")]
    public async Task An_edit_re_checks_the_minimum_against_the_new_subtotal()
    {
        await using var f = await Fixture.CreateAsync();
        // 2 of each at placement: S = 200,000, clears the 150,000 minimum.
        await f.T.VoucherAsync("MIN150", DataEntities.VoucherType.Fixed, 20_000m, minSubtotal: 150_000m);
        var orderId = await f.PlaceAsync("MIN150", qty: 2);
        Assert.Equal(20_000m, (await f.T.NewContext().PriceSnapshots.SingleAsync(x => x.OrderId == orderId)).VoucherDiscount);

        // Back down to one of each: S = 100,000, below the frozen minimum.
        var edit = await f.T.Orders().EditLinesAsync(
            orderId, [new CartLine(f.Pho.Id, 1), new CartLine(f.BanhMi.Id, 1)], f.T.CustomerActor);
        Assert.True(edit.Succeeded, string.Join("; ", edit.Errors.Select(e => e.Message)));

        await using var check = f.T.NewContext();
        var s = await check.PriceSnapshots.SingleAsync(x => x.OrderId == orderId);
        Assert.Equal(S, s.Subtotal);
        Assert.Equal(0m, s.VoucherDiscount);          // the minimum is re-tested, not carried over
        Assert.Equal(Basis, s.FoodTotal);
        Assert.Equal(NoVoucherTotal, s.RoundedTotal);

        // The order still points at the voucher, and the terms are still frozen on it: the discount
        // comes back if the customer puts the items back.
        Assert.Equal(150_000m, s.VoucherMinSubtotal);
    }

    [Fact(DisplayName = "TC-VCH-24: at most one voucher per order - the code applied last is the one that counts (BR9, FR28)")]
    public async Task Only_one_voucher_can_be_applied()
    {
        await using var f = await Fixture.CreateAsync();
        await f.T.VoucherAsync("TEN", DataEntities.VoucherType.Percent, 10m, maxDiscount: 50_000m);
        await f.T.VoucherAsync("FLAT25", DataEntities.VoucherType.Fixed, 25_000m);

        // OrderDraft carries a single VoucherCode, so there is no shape in which two can arrive.
        // Applying a second code at checkout overwrites the first rather than adding to it.
        var first = await f.QuoteAsync("TEN");
        var second = await f.QuoteAsync("FLAT25");

        Assert.Equal(9_000m, first.Breakdown.VoucherDiscount);
        Assert.Equal(25_000m, second.Breakdown.VoucherDiscount);

        // And the order that gets placed carries exactly one voucher id.
        var orderId = await f.PlaceAsync("FLAT25");
        await using var check = f.T.NewContext();
        var order = await check.Orders.SingleAsync(o => o.Id == orderId);
        Assert.NotNull(order.VoucherId);
        Assert.Equal(25_000m, (await check.PriceSnapshots.SingleAsync(x => x.OrderId == orderId)).VoucherDiscount);
    }
}

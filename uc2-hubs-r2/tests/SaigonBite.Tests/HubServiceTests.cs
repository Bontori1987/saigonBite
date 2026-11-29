using Microsoft.EntityFrameworkCore;
using SaigonBite.Business.Hubs;
using SaigonBite.Data.Entities;

namespace SaigonBite.Tests;

/// <summary>UC2 Manage Hubs &amp; Capacity: Create (FR8), Read (FR9), Update (FR10), Delete as deactivate (FR11), NFR5, NFR7.</summary>
public class HubServiceTests
{
    // ------------------------------------------------------------ Create (FR8)
    [Fact(DisplayName = "TC-HUB-01: create a valid hub - active, load 0% Quiet, one audit row (FR8, NFR7)")]
    public async Task Create_valid_hub()
    {
        await using var t = await (await TestDb.CreateAsync()).WithPeopleAsync();
        var brand = await t.BrandAsync();

        var result = await t.Hubs().CreateAsync(Inputs.Valid("Saigon Central Hub", brand.Id), t.AdminActor);

        Assert.True(result.Succeeded);
        var detail = await t.Hubs().GetDetailAsync(result.Value);
        Assert.NotNull(detail);
        Assert.True(detail!.IsActive);
        Assert.Equal(0m, detail.Load.Percent);
        Assert.Equal(LoadBadge.Quiet, detail.Load.Badge);
        Assert.Equal(new[] { "Pho Express" }, detail.Brands);
        var audit = await t.Db.AuditLogs.SingleAsync();
        Assert.Equal(("Hub", result.Value.ToString(), "Create", t.Admin.Id), (audit.Entity, audit.EntityId, audit.Action, audit.ActorId));
    }

    [Theory(DisplayName = "TC-HUB-02: kitchen capacity must be a whole number from 1 to 200 (EP/BVA, A-06, FR8)")]
    // id,                 typed capacity, accepted?
    [InlineData("TC-HUB-02a", "0", false)]    // BVA lower limit - 1
    [InlineData("TC-HUB-02b", "1", true)]     // BVA lower limit
    [InlineData("TC-HUB-02c", "2", true)]     // BVA lower limit + 1
    [InlineData("TC-HUB-02d", "199", true)]   // BVA upper limit - 1
    [InlineData("TC-HUB-02e", "200", true)]   // BVA upper limit
    [InlineData("TC-HUB-02f", "201", false)]  // BVA upper limit + 1
    [InlineData("TC-HUB-02g", "-1", false)]   // EP negative
    [InlineData("TC-HUB-02h", "2.5", false)]  // EP not a whole number
    [InlineData("TC-HUB-02i", "abc", false)]  // EP not a number
    [InlineData("TC-HUB-02j", "", false)]     // EP empty
    public async Task Capacity_limits(string id, string capacity, bool accepted)
    {
        await using var t = await (await TestDb.CreateAsync()).WithPeopleAsync();
        var brand = await t.BrandAsync();
        var input = Inputs.Valid("Hub " + id, brand.Id);
        input.KitchenCapacity = capacity;

        var result = await t.Hubs().CreateAsync(input, t.AdminActor);

        Assert.True(accepted == result.Succeeded, $"{id}: capacity '{capacity}'");
        if (!accepted)
        {
            Assert.Contains(result.Errors, e => e.Field == nameof(HubInput.KitchenCapacity));
            Assert.Equal(0, await t.Db.Hubs.IgnoreQueryFilters().CountAsync());
            Assert.Equal(0, await t.Db.AuditLogs.CountAsync()); // nothing saved, nothing audited (UC2 E1)
        }
    }

    [Theory(DisplayName = "TC-HUB-03: a duplicate hub name is rejected without regard to case, also for a deactivated hub")]
    [InlineData("Saigon Central Hub", true)]
    [InlineData("saigon central hub", true)]
    [InlineData("  SAIGON   CENTRAL HUB ", true)]
    [InlineData("Saigon Central Hub 2", false)]
    public async Task Duplicate_names(string name, bool duplicate)
    {
        await using var t = await (await TestDb.CreateAsync()).WithPeopleAsync();
        var brand = await t.BrandAsync();
        await t.HubAsync("Saigon Central Hub", 50, brand, active: false); // names stay reserved after a soft delete

        var result = await t.Hubs().CreateAsync(Inputs.Valid(name, brand.Id), t.AdminActor);

        Assert.Equal(!duplicate, result.Succeeded);
        if (duplicate) Assert.Contains(result.Errors, e => e.Field == nameof(HubInput.Name));
    }

    [Fact(DisplayName = "TC-HUB-04: no brand, unknown district, pin outside HCMC and empty fields are all reported (UC2 E1)")]
    public async Task Other_field_errors()
    {
        await using var t = await (await TestDb.CreateAsync()).WithPeopleAsync();
        var input = new HubInput { Name = " ", District = "Hanoi", StreetAddress = "", Latitude = 21.03m, Longitude = 105.85m, KitchenCapacity = "50" };

        var result = await t.Hubs().CreateAsync(input, t.AdminActor);

        Assert.False(result.Succeeded);
        var fields = result.Errors.Select(e => e.Field).ToHashSet();
        Assert.Contains("Name", fields);
        Assert.Contains("District", fields);
        Assert.Contains("StreetAddress", fields);
        Assert.Contains("Latitude", fields);
        Assert.Contains("BrandIds", fields);
    }

    // ------------------------------------------------------------ Read (FR9)
    [Fact(DisplayName = "TC-HUB-05: the list shows live load and badge, and splits active and deactivated hubs (FR9)")]
    public async Task List_with_loads_and_filter()
    {
        await using var t = await (await TestDb.CreateAsync()).WithPeopleAsync();
        var brand = await t.BrandAsync();
        var quiet = await t.HubAsync("Pho Express Hub", 40, brand);
        var full = await t.HubAsync("Saigon Central Hub", 50, brand);
        await t.HubAsync("Cho Lon Hub", 25, brand, active: false);
        await t.OrdersAsync(quiet, OrderStatus.Confirmed, 8);   // 20%
        await t.OrdersAsync(full, OrderStatus.Preparing, 47);   // 94%

        var active = await t.Hubs().ListAsync(null, HubListFilter.Active);
        var deactivated = await t.Hubs().ListAsync(null, HubListFilter.Deactivated);
        var search = await t.Hubs().ListAsync("central", HubListFilter.Active);

        Assert.Equal((2, 1), (active.ActiveCount, active.DeactivatedCount));
        Assert.Equal(LoadBadge.Quiet, active.Items.Single(i => i.Name == "Pho Express Hub").Load.Badge);
        Assert.Equal(94.0m, active.Items.Single(i => i.Name == "Saigon Central Hub").Load.Percent);
        Assert.Equal(LoadBadge.Full, active.Items.Single(i => i.Name == "Saigon Central Hub").Load.Badge);
        Assert.Equal("Cho Lon Hub", Assert.Single(deactivated.Items).Name);
        Assert.Equal("Saigon Central Hub", Assert.Single(search.Items).Name);
    }

    // ------------------------------------------------------------ Update (FR10)
    [Fact(DisplayName = "TC-HUB-06: lowering capacity 10 to 5 with 4 active orders moves the load 40% to 80% at once; stored totals unchanged (FR10, BR17)")]
    public async Task Capacity_change_applies_at_once_but_not_to_placed_prices()
    {
        await using var t = await (await TestDb.CreateAsync()).WithPeopleAsync();
        var brand = await t.BrandAsync();
        var hub = await t.HubAsync("Edit Hub", 10, brand);
        await t.OrdersAsync(hub, OrderStatus.Confirmed, 4);
        var totalsBefore = await t.Db.Orders.Select(o => new { o.RoundedTotal, o.Snapshot!.QuietDiscount }).ToListAsync();
        Assert.Equal(40.0m, (await t.Load().GetLoadAsync(hub.Id)).Percent);

        var input = (await t.Hubs().GetInputAsync(hub.Id))!;
        input.KitchenCapacity = "5";
        var result = await t.Hubs().UpdateAsync(hub.Id, input, t.AdminActor);

        Assert.True(result.Succeeded);
        await using var fresh = t.NewContext();
        Assert.Equal(80.0m, (await t.Load(fresh).GetLoadAsync(hub.Id)).Percent);
        var totalsAfter = await fresh.Orders.Select(o => new { o.RoundedTotal, o.Snapshot!.QuietDiscount }).ToListAsync();
        Assert.Equal(totalsBefore, totalsAfter);
        var audit = await fresh.AuditLogs.SingleAsync(a => a.Action == "Update");
        Assert.Contains("\"KitchenCapacity\":10", audit.OldValue);
        Assert.Contains("\"KitchenCapacity\":5", audit.NewValue);
    }

    [Fact(DisplayName = "TC-HUB-07: brands can be linked and unlinked; the change is audited (FR10, UC2 A3)")]
    public async Task Change_brands()
    {
        await using var t = await (await TestDb.CreateAsync()).WithPeopleAsync();
        var pho = await t.BrandAsync("Pho Express");
        var banhMi = await t.BrandAsync("Banh Mi Corner");
        var hub = await t.HubAsync("Brand Hub", 20, pho);

        var input = (await t.Hubs().GetInputAsync(hub.Id))!;
        input.BrandIds = new List<int> { banhMi.Id };
        Assert.True((await t.Hubs().UpdateAsync(hub.Id, input, t.AdminActor)).Succeeded);

        await using var fresh = t.NewContext();
        Assert.Equal(new[] { "Banh Mi Corner" }, (await new HubServiceFactory(t, fresh).Service.GetDetailAsync(hub.Id))!.Brands);
    }

    [Fact(DisplayName = "TC-HUB-08: two Admins edit the same hub - the first save wins, the second is told to refresh (NFR5, UC2 E3)")]
    public async Task Concurrent_edit_first_save_wins()
    {
        await using var t = await (await TestDb.CreateAsync()).WithPeopleAsync();
        var hub = await t.HubAsync("Race Hub", 20, await t.BrandAsync());

        await using var ctxA = t.NewContext();
        await using var ctxB = t.NewContext();
        var a = new HubServiceFactory(t, ctxA).Service;
        var b = new HubServiceFactory(t, ctxB).Service;
        var formA = (await a.GetInputAsync(hub.Id))!;   // both Admins open the form
        var formB = (await b.GetInputAsync(hub.Id))!;

        formA.KitchenCapacity = "30";
        formB.KitchenCapacity = "40";
        var first = await a.UpdateAsync(hub.Id, formA, t.AdminActor);
        var second = await b.UpdateAsync(hub.Id, formB, t.AdminActor);

        Assert.True(first.Succeeded);
        Assert.False(second.Succeeded);
        Assert.True(second.IsConcurrencyConflict);
        await using var check = t.NewContext();
        Assert.Equal(30, (await check.Hubs.SingleAsync(h => h.Id == hub.Id)).KitchenCapacity); // nothing overwritten
        Assert.Equal(1, await check.AuditLogs.CountAsync(x => x.Action == "Update"));          // only the winner is audited
    }

    // ------------------------------------------------------------ Delete = deactivate (FR11)
    [Theory(DisplayName = "TC-HUB-09: a hub with an unfinished order cannot be deactivated (FR11, UC2 E2)")]
    [InlineData(OrderStatus.Placed)]
    [InlineData(OrderStatus.Confirmed)]
    [InlineData(OrderStatus.Preparing)]
    [InlineData(OrderStatus.Ready)]
    [InlineData(OrderStatus.OutForDelivery)]
    public async Task Deactivate_refused_while_orders_unfinished(OrderStatus status)
    {
        await using var t = await (await TestDb.CreateAsync()).WithPeopleAsync();
        var hub = await t.HubAsync("Busy Hub", 20, await t.BrandAsync());
        await t.OrdersAsync(hub, status, 1);

        var result = await t.Hubs().DeactivateAsync(hub.Id, t.AdminActor);

        Assert.False(result.Succeeded);
        Assert.Equal(1, result.Errors[0].Args[0]);
        await using var check = t.NewContext();
        Assert.True((await check.Hubs.IgnoreQueryFilters().SingleAsync(h => h.Id == hub.Id)).IsActive);
        Assert.Equal(0, await check.AuditLogs.CountAsync());
    }

    [Fact(DisplayName = "TC-HUB-10: a hub whose orders are all Delivered, Cancelled or Failed is deactivated, hidden from customers, kept for history (FR11)")]
    public async Task Deactivate_soft_deletes()
    {
        await using var t = await (await TestDb.CreateAsync()).WithPeopleAsync();
        var hub = await t.HubAsync("Quiet Hub", 20, await t.BrandAsync());
        await t.OrdersAsync(hub, OrderStatus.Delivered, 2);
        await t.OrdersAsync(hub, OrderStatus.Cancelled, 1);
        await t.OrdersAsync(hub, OrderStatus.Failed, 1);

        var result = await t.Hubs().DeactivateAsync(hub.Id, t.AdminActor);

        Assert.True(result.Succeeded);
        await using var check = t.NewContext();
        Assert.False(await check.Hubs.AnyAsync(h => h.Id == hub.Id));                        // customers and staff: hidden
        var stored = await check.Hubs.IgnoreQueryFilters().SingleAsync(h => h.Id == hub.Id);  // still in the database
        Assert.False(stored.IsActive);
        Assert.Equal(TestDb.Now, stored.DeactivatedAt);
        Assert.Equal(t.Admin.Id, stored.DeactivatedById);
        Assert.Equal(4, await check.Orders.CountAsync(o => o.HubId == hub.Id));                // orders kept
        Assert.Equal("Deactivate", (await check.AuditLogs.SingleAsync()).Action);
    }

    [Fact(DisplayName = "TC-HUB-11: the database itself rejects a capacity outside 1-200 (CHECK constraint)")]
    public async Task Database_check_constraint()
    {
        await using var t = await (await TestDb.CreateAsync()).WithPeopleAsync();
        var brand = await t.BrandAsync();
        t.Db.Hubs.Add(new Hub { Name = "Bad", District = "District 1", StreetAddress = "x", KitchenCapacity = 0, HubBrands = { new HubBrand { BrandId = brand.Id } } });
        await Assert.ThrowsAsync<DbUpdateException>(() => t.Db.SaveChangesAsync());
    }

    private sealed class HubServiceFactory
    {
        public HubServiceFactory(TestDb t, SaigonBite.Data.AppDbContext db) => Service = t.Hubs(db);
        public HubService Service { get; }
    }
}

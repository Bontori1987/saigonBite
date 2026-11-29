using Microsoft.EntityFrameworkCore;
using SaigonBite.Business.Common;
using SaigonBite.Business.Hubs;
using SaigonBite.Business.Reports;
using SaigonBite.Data.Entities;

namespace SaigonBite.Tests;

/// <summary>FR12, BR5, A-08: the city-wide heavy-rain flag.</summary>
public class RainFlagTests
{
    [Fact(DisplayName = "TC-RAIN-01: switching the flag on records who and when, and writes one audit row (FR12, NFR7)")]
    public async Task Switch_on_is_recorded()
    {
        await using var t = await (await TestDb.CreateAsync()).WithPeopleAsync();
        Assert.False((await t.Settings().GetHeavyRainAsync()).IsOn); // no row yet = off

        Assert.True((await t.Settings().SetHeavyRainAsync(true, t.AdminActor)).Succeeded);

        var state = await t.Settings().GetHeavyRainAsync();
        Assert.True(state.IsOn);
        Assert.Equal("Test Admin", state.ChangedBy);
        Assert.Equal(TestDb.Now, state.ChangedAt);
        var audit = await t.Db.AuditLogs.SingleAsync();
        Assert.Equal(("SystemSetting", "HeavyRain", "Off", "On"), (audit.Entity, audit.EntityId, audit.OldValue, audit.NewValue));
    }

    [Fact(DisplayName = "TC-RAIN-02: setting the flag to the value it already has changes and audits nothing")]
    public async Task Same_value_is_not_audited()
    {
        await using var t = await (await TestDb.CreateAsync()).WithPeopleAsync();
        await t.Settings().SetHeavyRainAsync(true, t.AdminActor);
        await t.Settings().SetHeavyRainAsync(true, t.AdminActor);
        await t.Settings().SetHeavyRainAsync(false, t.AdminActor);
        Assert.Equal(2, await t.Db.AuditLogs.CountAsync());
    }

    [Theory(DisplayName = "TC-RAIN-03: only a System Admin can switch the flag (NFR4)")]
    [InlineData(UserRole.KitchenStaff)]
    [InlineData(UserRole.Shipper)]
    [InlineData(UserRole.Customer)]
    public async Task Non_admin_is_refused(UserRole role)
    {
        await using var t = await (await TestDb.CreateAsync()).WithPeopleAsync();
        var result = await t.Settings().SetHeavyRainAsync(true, new Actor(t.Admin.Id, role));
        Assert.False(result.Succeeded);
        Assert.False((await t.Settings().GetHeavyRainAsync()).IsOn);
    }
}

/// <summary>Report R2 Hub Utilization: FR50, FR51, A-13, FR11 (deactivated hubs stay listed).</summary>
public class HubUtilizationReportTests
{
    private static readonly DateOnly Day = new(2026, 11, 15);
    private static DateTime At(int h, int m, int dayOffset = 0) => Day.AddDays(dayOffset).ToDateTime(new TimeOnly(h, m));

    [Fact(DisplayName = "TC-R2-01: FR50 check - confirmed 10:00/ready 10:20 and 10:10/10:40 average 25.0 minutes")]
    public async Task Average_preparation_time()
    {
        await using var t = await (await TestDb.CreateAsync()).WithPeopleAsync();
        var hub = await t.HubAsync("R2 Hub", 20, await t.BrandAsync());
        t.Order(hub, OrderStatus.Delivered, At(9, 55), confirmedAt: At(10, 0), readyAt: At(10, 20));
        t.Order(hub, OrderStatus.Delivered, At(10, 5), confirmedAt: At(10, 10), readyAt: At(10, 40));
        await t.Db.SaveChangesAsync();

        var report = (await t.R2().BuildAsync(Day, Day, null)).Value!;

        var row = Assert.Single(report.Rows);
        Assert.Equal(25.0m, row.AvgPrepMinutes);
        Assert.Equal(2, row.OrdersHandled);
        Assert.Equal(25.0m, report.Totals.AvgPrepMinutes);
    }

    [Fact(DisplayName = "TC-R2-02: orders handled counts only orders that reached Confirmed (A-13)")]
    public async Task Orders_handled_definition()
    {
        await using var t = await (await TestDb.CreateAsync()).WithPeopleAsync();
        var hub = await t.HubAsync("R2 Hub", 20, await t.BrandAsync());
        t.Order(hub, OrderStatus.Delivered, At(11, 0), confirmedAt: At(11, 5), readyAt: At(11, 25));
        t.Order(hub, OrderStatus.Preparing, At(11, 0), confirmedAt: At(11, 3));   // handled, not yet prepared
        t.Order(hub, OrderStatus.Placed, At(11, 0));                               // never confirmed
        t.Order(hub, OrderStatus.Cancelled, At(11, 0));                            // cancelled while Placed
        await t.Db.SaveChangesAsync();

        var row = Assert.Single((await t.R2().BuildAsync(Day, Day, null)).Value!.Rows);

        Assert.Equal(2, row.OrdersHandled);
        Assert.Equal(1, row.OrdersPrepared);
        Assert.Equal(20.0m, row.AvgPrepMinutes);
    }

    [Fact(DisplayName = "TC-R2-03: Quiet Kitchen discounts count orders with Q > 0 that were not Cancelled, with the VND total (A-13)")]
    public async Task Quiet_discounts()
    {
        await using var t = await (await TestDb.CreateAsync()).WithPeopleAsync();
        var hub = await t.HubAsync("R2 Hub", 20, await t.BrandAsync());
        t.Order(hub, OrderStatus.Delivered, At(12, 0), quietDiscount: 20_000m, confirmedAt: At(12, 2));
        t.Order(hub, OrderStatus.Delivered, At(12, 0), quietDiscount: 12_345.6m, confirmedAt: At(12, 2));
        t.Order(hub, OrderStatus.Cancelled, At(12, 0), quietDiscount: 5_000m, confirmedAt: At(12, 2)); // excluded
        t.Order(hub, OrderStatus.Delivered, At(12, 0), quietDiscount: 0m, confirmedAt: At(12, 2));     // not Quiet
        await t.Db.SaveChangesAsync();

        var row = Assert.Single((await t.R2().BuildAsync(Day, Day, null)).Value!.Rows);

        Assert.Equal(2, row.QuietDiscountCount);
        Assert.Equal(32_346L, row.QuietDiscountTotal); // 32,345.6 rounded once
    }

    [Theory(DisplayName = "TC-R2-04: date range boundaries - From and To days are inclusive, in Vietnam time (BVA)")]
    [InlineData(-1, 23, 59, false)] // the evening before From
    [InlineData(0, 0, 0, true)]     // From, 00:00
    [InlineData(0, 23, 59, true)]   // To, 23:59
    [InlineData(1, 0, 0, false)]    // the day after To, 00:00
    public async Task Date_boundaries(int dayOffset, int hour, int minute, bool included)
    {
        await using var t = await (await TestDb.CreateAsync()).WithPeopleAsync();
        var hub = await t.HubAsync("R2 Hub", 20, await t.BrandAsync());
        var placed = At(hour, minute, dayOffset);
        t.Order(hub, OrderStatus.Delivered, placed, confirmedAt: placed.AddMinutes(2));
        await t.Db.SaveChangesAsync();

        var report = (await t.R2().BuildAsync(Day, Day, null)).Value!;

        Assert.Equal(included ? 1 : 0, report.Totals.OrdersHandled);
    }

    [Fact(DisplayName = "TC-R2-05: a deactivated hub stays listed for a period in which it had orders, and is left out otherwise (FR11)")]
    public async Task Deactivated_hub_in_history()
    {
        await using var t = await (await TestDb.CreateAsync()).WithPeopleAsync();
        var brand = await t.BrandAsync();
        var closed = await t.HubAsync("Cho Lon Hub", 25, brand, active: false);
        await t.HubAsync("Open Hub", 25, brand);
        t.Order(closed, OrderStatus.Delivered, At(10, 0, -3), confirmedAt: At(10, 5, -3));
        await t.Db.SaveChangesAsync();

        var past = (await t.R2().BuildAsync(Day.AddDays(-3), Day.AddDays(-3), null)).Value!;
        var today = (await t.R2().BuildAsync(Day, Day, null)).Value!;

        var row = past.Rows.Single(r => r.HubName == "Cho Lon Hub");
        Assert.False(row.IsActive);
        Assert.Equal(1, row.OrdersHandled);
        Assert.DoesNotContain(today.Rows, r => r.HubName == "Cho Lon Hub");
        Assert.Contains(today.Rows, r => r.HubName == "Open Hub"); // active hubs are always listed
    }

    [Fact(DisplayName = "TC-R2-06: filtering by hub returns only that hub")]
    public async Task Hub_filter()
    {
        await using var t = await (await TestDb.CreateAsync()).WithPeopleAsync();
        var brand = await t.BrandAsync();
        var a = await t.HubAsync("Hub A", 20, brand);
        var b = await t.HubAsync("Hub B", 20, brand);
        t.Order(a, OrderStatus.Delivered, At(10, 0), confirmedAt: At(10, 1));
        t.Order(b, OrderStatus.Delivered, At(10, 0), confirmedAt: At(10, 1));
        await t.Db.SaveChangesAsync();

        var report = (await t.R2().BuildAsync(Day, Day, b.Id)).Value!;

        Assert.Equal("Hub B", Assert.Single(report.Rows).HubName);
    }

    [Fact(DisplayName = "TC-R2-07: an end date before the start date is refused")]
    public async Task Invalid_range()
    {
        await using var t = await TestDb.CreateAsync();
        var result = await t.R2().BuildAsync(Day, Day.AddDays(-1), null);
        Assert.False(result.Succeeded);
    }

    [Fact(DisplayName = "TC-R2-08: the CSV export has the same rows and totals as the screen (FR51)")]
    public async Task Csv_matches_screen()
    {
        await using var t = await (await TestDb.CreateAsync()).WithPeopleAsync();
        var brand = await t.BrandAsync();
        var a = await t.HubAsync("Hub, with comma", 20, brand);
        var b = await t.HubAsync("Hub B", 10, brand);
        t.Order(a, OrderStatus.Delivered, At(10, 0), quietDiscount: 15_000m, confirmedAt: At(10, 2), readyAt: At(10, 20));
        t.Order(a, OrderStatus.Delivered, At(11, 0), confirmedAt: At(11, 2), readyAt: At(11, 32));
        t.Order(b, OrderStatus.Delivered, At(12, 0), quietDiscount: 7_500m, confirmedAt: At(12, 1), readyAt: At(12, 13));
        await t.Db.SaveChangesAsync();

        var report = (await t.R2().BuildAsync(Day, Day, null)).Value!;
        var lines = HubUtilizationCsv.Write(report).TrimEnd().Split(Environment.NewLine);

        Assert.Equal(2 + report.Rows.Count + 1, lines.Length);               // title, header, rows, total
        Assert.StartsWith("\"Hub, with comma\",", lines[2]);                  // quoted correctly
        var total = lines[^1].Split(',');
        Assert.Equal(report.Totals.OrdersHandled.ToString(), total[3]);
        Assert.Equal(report.Totals.AvgPrepMinutes!.Value.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture), total[5]);
        Assert.Equal(report.Totals.QuietDiscountCount.ToString(), total[8]);
        Assert.Equal(report.Totals.QuietDiscountTotal.ToString(), total[9]);
        Assert.Equal(3, report.Totals.OrdersHandled);
        Assert.Equal(22_500L, report.Totals.QuietDiscountTotal);
    }

    [Fact(DisplayName = "TC-R2-09: current load in R2 comes from the same HubLoadCalculator as the hub list")]
    public async Task Current_load_is_live()
    {
        await using var t = await (await TestDb.CreateAsync()).WithPeopleAsync();
        var hub = await t.HubAsync("Live Hub", 10, await t.BrandAsync());
        await t.OrdersAsync(hub, OrderStatus.Preparing, 9);

        var row = Assert.Single((await t.R2().BuildAsync(DateOnly.FromDateTime(TestDb.Now), DateOnly.FromDateTime(TestDb.Now), null)).Value!.Rows);
        var listed = (await t.Hubs().ListAsync(null, HubListFilter.Active)).Items.Single();

        Assert.Equal(LoadBadge.Full, row.CurrentLoad.Badge);
        Assert.Equal(listed.Load, row.CurrentLoad);
    }
}

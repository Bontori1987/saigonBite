using Microsoft.Extensions.Options;
using SaigonBite.Business.Hubs;
using SaigonBite.Business.Options;
using SaigonBite.Data.Entities;

namespace SaigonBite.Tests;

/// <summary>
/// BR7 (Quiet below 30%) and BR8 (Full at 90% or more), FR9, FR22, FR26, A-06.
/// Equivalence partitions: Quiet [0, 30%), Normal [30%, 90%), Full [90%, ∞). Boundary values on each side of
/// 30% and 90%, plus capacities whose thresholds are not whole numbers (3, 7) and the capacity limits 1 and 200.
/// </summary>
public class HubLoadCalculatorTests
{
    private static readonly HubLoadCalculator Calc = new(null!, Options.Create(new PricingPolicy()));

    [Theory(DisplayName = "TC-LOAD: badge for active orders and capacity (EP/BVA, BR7/BR8)")]
    // id,                  active, capacity, percent, badge
    [InlineData("TC-LOAD-01", 0, 10, 0.0, LoadBadge.Quiet)]      // EP Quiet, lower bound
    [InlineData("TC-LOAD-02", 2, 10, 20.0, LoadBadge.Quiet)]     // EP Quiet
    [InlineData("TC-LOAD-03", 29, 100, 29.0, LoadBadge.Quiet)]   // BVA 30% - 1
    [InlineData("TC-LOAD-04", 30, 100, 30.0, LoadBadge.Normal)]  // BVA exactly 30%
    [InlineData("TC-LOAD-05", 31, 100, 31.0, LoadBadge.Normal)]  // BVA 30% + 1
    [InlineData("TC-LOAD-06", 62, 100, 62.0, LoadBadge.Normal)]  // EP Normal
    [InlineData("TC-LOAD-07", 89, 100, 89.0, LoadBadge.Normal)]  // BVA 90% - 1
    [InlineData("TC-LOAD-08", 90, 100, 90.0, LoadBadge.Full)]    // BVA exactly 90%
    [InlineData("TC-LOAD-09", 91, 100, 91.0, LoadBadge.Full)]    // BVA 90% + 1
    [InlineData("TC-LOAD-10", 12, 10, 120.0, LoadBadge.Full)]    // EP over capacity (A-07, UC2 A2)
    [InlineData("TC-LOAD-11", 0, 1, 0.0, LoadBadge.Quiet)]       // capacity 1 (lower limit)
    [InlineData("TC-LOAD-12", 1, 1, 100.0, LoadBadge.Full)]      // capacity 1
    [InlineData("TC-LOAD-13", 1, 3, 33.3, LoadBadge.Normal)]     // 33.33...% shown to one decimal
    [InlineData("TC-LOAD-14", 2, 7, 28.6, LoadBadge.Quiet)]      // 28.57% < 30% (integer comparison, A-06)
    [InlineData("TC-LOAD-15", 6, 7, 85.7, LoadBadge.Normal)]     // 85.71% < 90%
    [InlineData("TC-LOAD-16", 59, 200, 29.5, LoadBadge.Quiet)]   // capacity 200 (upper limit), just below 30%
    [InlineData("TC-LOAD-17", 180, 200, 90.0, LoadBadge.Full)]   // capacity 200, exactly 90%
    public void Classify_gives_the_right_badge(string id, int active, int capacity, double percent, LoadBadge badge)
    {
        var load = Calc.Classify(active, capacity);
        Assert.Equal((decimal)percent, load.Percent);
        Assert.True(load.Badge == badge, $"{id}: expected {badge}, got {load.Badge}");
        Assert.Equal(badge != LoadBadge.Full, load.AcceptsNewOrders);       // FR22
        Assert.Equal(badge == LoadBadge.Quiet, load.QuietDiscountApplies);  // FR26
    }

    [Theory(DisplayName = "TC-LOAD-18: capacity below 1 is rejected (A-06, no division by zero)")]
    [InlineData(0)]
    [InlineData(-1)]
    public void Classify_rejects_capacity_below_one(int capacity) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Calc.Classify(0, capacity));

    [Fact(DisplayName = "TC-LOAD-19: FR9 check - capacity 10 with 2 Confirmed, 1 Preparing, 4 Placed is 30% Normal")]
    public async Task Placed_orders_do_not_count()
    {
        await using var t = await (await TestDb.CreateAsync()).WithPeopleAsync();
        var hub = await t.HubAsync("Load Hub", 10, await t.BrandAsync());
        await t.OrdersAsync(hub, OrderStatus.Confirmed, 2);
        await t.OrdersAsync(hub, OrderStatus.Preparing, 1);
        await t.OrdersAsync(hub, OrderStatus.Placed, 4);
        await t.OrdersAsync(hub, OrderStatus.Ready, 3);      // finished cooking: not counted either
        await t.OrdersAsync(hub, OrderStatus.Delivered, 5);

        var load = await t.Load().GetLoadAsync(hub.Id);

        Assert.Equal(3, load.ActiveOrders);
        Assert.Equal(30.0m, load.Percent);
        Assert.Equal(LoadBadge.Normal, load.Badge);
    }
}

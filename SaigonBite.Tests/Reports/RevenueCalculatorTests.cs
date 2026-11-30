using SaigonBite.Domain.Orders;
using SaigonBite.Domain.Pricing;
using SaigonBite.Domain.Reports;
using Xunit;

namespace SaigonBite.Tests.Reports;

/// <summary>R1 Revenue: FR17 (deleted items still counted), FR45 (Failed excluded), FR39 (Cancelled excluded).</summary>
public class RevenueCalculatorTests
{
    private static RevenueOrder Order(int id, OrderStatus st, PaymentMethod m, decimal total, params RevenueLine[] lines)
        => new(id, st, m, total, lines);

    private static readonly RevenueLine Pho = new("Pho Express", "noodles", 2, 45_000m);       // 90,000
    private static readonly RevenueLine Tea = new("Pho Express", "drinks", 1, 15_000m);        // 15,000
    private static readonly RevenueLine Rice = new("Com Tam House", "rice", 3, 50_000m);       // 150,000

    [Fact]
    public void Empty_range_gives_zero_report()
    {
        var r = RevenueCalculator.Build([]);
        Assert.Equal(0, r.OrderCount);
        Assert.Equal(0m, r.TotalRevenue);
        Assert.Empty(r.ByBrandCategory);
        Assert.Empty(r.ByPaymentMethod);
    }

    [Fact]
    public void Cancelled_and_Failed_orders_are_excluded()
    {
        var r = RevenueCalculator.Build(
        [
            Order(1, OrderStatus.Delivered, PaymentMethod.MoMo, 110_000m, Pho, Tea),
            Order(2, OrderStatus.Cancelled, PaymentMethod.MoMo, 999_000m, Rice),
            Order(3, OrderStatus.Failed, PaymentMethod.CashOnDelivery, 888_000m, Rice),
        ]);
        Assert.Equal(1, r.OrderCount);
        Assert.Equal(110_000m, r.TotalRevenue);
        Assert.DoesNotContain(r.ByBrandCategory, x => x.Brand == "Com Tam House");
    }

    [Fact]
    public void Open_orders_in_any_other_state_are_counted()
    {
        var states = new[] { OrderStatus.Placed, OrderStatus.Confirmed, OrderStatus.Preparing, OrderStatus.Ready, OrderStatus.OutForDelivery, OrderStatus.Delivered };
        var r = RevenueCalculator.Build(states.Select((s, i) => Order(i + 1, s, PaymentMethod.CashOnDelivery, 100_000m, Pho)));
        Assert.Equal(6, r.OrderCount);
        Assert.Equal(600_000m, r.TotalRevenue);
    }

    [Fact]
    public void Groups_by_brand_and_category()
    {
        var r = RevenueCalculator.Build(
        [
            Order(1, OrderStatus.Delivered, PaymentMethod.MoMo, 110_000m, Pho, Tea),
            Order(2, OrderStatus.Delivered, PaymentMethod.PayPal, 150_000m, Rice),
            Order(3, OrderStatus.Delivered, PaymentMethod.CashOnDelivery, 90_000m, Pho),
        ]);
        var noodles = r.ByBrandCategory.Single(x => x.Brand == "Pho Express" && x.Category == "noodles");
        Assert.Equal(4, noodles.Units);
        Assert.Equal(180_000m, noodles.Revenue);                                   // 2 orders x 90,000
        Assert.Equal(15_000m, r.ByBrandCategory.Single(x => x.Category == "drinks").Revenue);
        Assert.Equal(150_000m, r.ByBrandCategory.Single(x => x.Brand == "Com Tam House").Revenue);
    }

    [Fact]
    public void Groups_by_payment_method_using_rounded_totals()
    {
        var r = RevenueCalculator.Build(
        [
            Order(1, OrderStatus.Delivered, PaymentMethod.MoMo, 110_000m, Pho, Tea),
            Order(2, OrderStatus.Delivered, PaymentMethod.MoMo, 65_000m, Pho),
            Order(3, OrderStatus.Delivered, PaymentMethod.CashOnDelivery, 205_000m, Rice),
        ]);
        var momo = r.ByPaymentMethod.Single(x => x.Method == PaymentMethod.MoMo);
        Assert.Equal(2, momo.Orders);
        Assert.Equal(175_000m, momo.Revenue);
        Assert.Equal(205_000m, r.ByPaymentMethod.Single(x => x.Method == PaymentMethod.CashOnDelivery).Revenue);
        Assert.Equal(380_000m, r.TotalRevenue);
        Assert.Equal(r.TotalRevenue, r.ByPaymentMethod.Sum(x => x.Revenue));       // methods add up to the total
    }

    [Fact]
    public void Deleted_brand_name_is_still_reported()                              // FR17: the service feeds old names via IgnoreQueryFilters
    {
        var r = RevenueCalculator.Build([Order(1, OrderStatus.Delivered, PaymentMethod.CashOnDelivery, 50_000m, new RevenueLine("Old Brand (deleted)", "rice", 1, 50_000m))]);
        Assert.Single(r.ByBrandCategory);
    }
}

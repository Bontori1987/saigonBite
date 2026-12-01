using SaigonBite.Domain.Orders;
using SaigonBite.Domain.Pricing;

namespace SaigonBite.Domain.Reports;

public sealed record RevenueLine(string Brand, string Category, int Quantity, decimal UnitPrice);
public sealed record RevenueOrder(int OrderId, OrderStatus Status, PaymentMethod Method, decimal RoundedTotal, IReadOnlyList<RevenueLine> Lines);

public sealed record BrandCategoryRevenue(string Brand, string Category, int Units, decimal Revenue);
public sealed record PaymentMethodRevenue(PaymentMethod Method, int Orders, decimal Revenue);
public sealed record RevenueReport(int OrderCount, decimal TotalRevenue,
                                   IReadOnlyList<BrandCategoryRevenue> ByBrandCategory,
                                   IReadOnlyList<PaymentMethodRevenue> ByPaymentMethod);

/// <summary>
/// Report R1 (UC7, FR17, FR33, FR35). Pure function so it is unit tested without a database.
/// Cancelled and Failed orders are excluded. Revenue of an order = its stored rounded total (BR11).
/// Revenue by brand/category = unit price snapshot x quantity of the lines (item sales, before fees and discounts).
/// </summary>
public static class RevenueCalculator
{
    public static RevenueReport Build(IEnumerable<RevenueOrder> orders)
    {
        var counted = orders.Where(o => o.Status is not (OrderStatus.Cancelled or OrderStatus.Failed)).ToList();

        var byBrandCategory = counted.SelectMany(o => o.Lines)
            .GroupBy(l => (l.Brand, l.Category))
            .Select(g => new BrandCategoryRevenue(g.Key.Brand, g.Key.Category, g.Sum(l => l.Quantity), g.Sum(l => l.Quantity * l.UnitPrice)))
            .OrderBy(r => r.Brand).ThenBy(r => r.Category).ToList();

        var byPayment = counted.GroupBy(o => o.Method)
            .Select(g => new PaymentMethodRevenue(g.Key, g.Count(), g.Sum(o => o.RoundedTotal)))
            .OrderBy(r => (int)r.Method).ToList();

        return new RevenueReport(counted.Count, counted.Sum(o => o.RoundedTotal), byBrandCategory, byPayment);
    }
}

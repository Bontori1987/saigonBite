// ---------------------------------------------------------------------------
// Report R1 Revenue (owner 523K0043, M3). FR17, FR33, FR35. Ported from M3's branch onto AppDbContext.
// The arithmetic is SaigonBite.Domain.Reports.RevenueCalculator, a pure function with its own tests.
// ---------------------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using SaigonBite.Business.Payments;
using SaigonBite.Data;
using SaigonBite.Domain.Reports;
using DomainOrderStatus = SaigonBite.Domain.Orders.OrderStatus;

namespace SaigonBite.Business.Reports;

public interface IRevenueReportService
{
    /// <summary>Both dates inclusive, by placement date (Vietnam local date).</summary>
    Task<RevenueReport> GetAsync(DateOnly from, DateOnly to);
}

public sealed class RevenueReportService : IRevenueReportService
{
    private readonly AppDbContext _db;

    public RevenueReportService(AppDbContext db) => _db = db;

    public async Task<RevenueReport> GetAsync(DateOnly from, DateOnly to)
    {
        var start = from.ToDateTime(TimeOnly.MinValue);
        var end = to.AddDays(1).ToDateTime(TimeOnly.MinValue);           // exclusive upper bound

        var orders = await _db.Orders.AsNoTracking()
            .Where(o => o.PlacedAt >= start && o.PlacedAt < end)
            .Select(o => new { o.Id, o.Status, o.PaymentMethod, o.RoundedTotal }).ToListAsync();

        // Soft-deleted items and brands are included on purpose: their old orders still count (FR17).
        var lineRows = await (
            from l in _db.OrderLines.AsNoTracking()
            join o in _db.Orders.Where(x => x.PlacedAt >= start && x.PlacedAt < end) on l.OrderId equals o.Id
            join mi in _db.MenuItems.IgnoreQueryFilters() on l.MenuItemId equals mi.Id
            join b in _db.Brands.IgnoreQueryFilters() on mi.BrandId equals b.Id
            select new { l.OrderId, Brand = b.Name, mi.Category, l.Quantity, l.UnitPrice }).ToListAsync();

        var linesByOrder = lineRows.ToLookup(x => x.OrderId, x => new RevenueLine(x.Brand, x.Category, x.Quantity, x.UnitPrice));
        return RevenueCalculator.Build(orders.Select(o =>
            new RevenueOrder(o.Id, Enum.Parse<DomainOrderStatus>(o.Status.ToString()), o.PaymentMethod.ToDomain(), o.RoundedTotal, linesByOrder[o.Id].ToList())));
    }
}

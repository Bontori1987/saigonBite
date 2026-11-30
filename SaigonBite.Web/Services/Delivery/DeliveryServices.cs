using Microsoft.EntityFrameworkCore;
using SaigonBite.Web.Payments;

namespace SaigonBite.Web.Services.Delivery;

// ============================================================================================
// Written against branch merge/payment-and-data-layer:
//   Order { Id, HubId, Status, PlacedAt, RoundedTotal, PaymentMethod, DeliveryAddress, IsCashCollected, ... }
//   Order.ShipperId is NEW (string?, FK-less) -> added in the patched OrderContracts.cs (FR43).
// Status changes go ONLY through IOrderTransitionService (OrderTransitionService.cs), which uses Nhi's OrderStateMachine.
// ============================================================================================

public sealed record DeliveryRow(int OrderId, int HubId, OrderStatus Status, DateTime PlacedAt, decimal Total,
                                 PaymentMethod Method, string Address, string? ShipperId, string? ShipperName)
{
    public bool IsCod => Method == PaymentMethod.CashOnDelivery;
}

public sealed record DeliveryResult(bool Ok, string? ErrorKey = null);

/// <summary>The ONLY way to change an order's status (BR15, FR46). Implemented in OrderTransitionService.cs:
/// validates with OrderStateMachine, writes the history row (FR47) and refunds on Cancelled / Failed (BR16).</summary>
public interface IOrderTransitionService
{
    Task<DeliveryResult> ChangeStatusAsync(int orderId, OrderStatus to, string actorRole, string actorUserId, string? reason);
}

public interface IDeliveryService
{
    Task<List<DeliveryRow>> KitchenQueueAsync(int hubId);
    Task<List<DeliveryRow>> ReadyBoardAsync();
    Task<DeliveryRow?> ActiveForShipperAsync(string shipperId);
    Task<DeliveryRow?> GetAsync(int orderId);
    Task<List<DeliveryRow>> HistoryAsync(int? hubId, string? shipperId, OrderStatus? status);
    Task<DeliveryResult> ClaimAsync(int orderId, string shipperId);                  // FR43: first claim wins
    Task<DeliveryResult> AssignAsync(int orderId, string shipperId);                 // FR43: Admin assign / reassign while Ready
    Task<DeliveryResult> DeliverAsync(int orderId, string shipperId, bool cashConfirmed); // FR44
}

public sealed class DeliveryService(SaigonBiteDbContext db, IOrderTransitionService transitions, IPaymentService payments) : IDeliveryService
{
    private static readonly OrderStatus[] Kitchen = [OrderStatus.Placed, OrderStatus.Confirmed, OrderStatus.Preparing, OrderStatus.Ready];

    private async Task<List<DeliveryRow>> Map(IQueryable<Order> q)
    {
        var orders = await q.AsNoTracking().OrderBy(o => o.PlacedAt).ToListAsync();          // map in memory: enum/ToString is not safe in SQL
        var ids = orders.Select(o => o.ShipperId).Where(s => s != null).Distinct().ToList();
        var names = await db.Set<AppUser>().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName);
        return orders.Select(o => new DeliveryRow(o.Id, o.HubId, o.Status, o.PlacedAt, o.RoundedTotal, o.PaymentMethod,
                         o.DeliveryAddress, o.ShipperId, o.ShipperId != null && names.TryGetValue(o.ShipperId, out var n) ? n : null)).ToList();
    }

    public Task<List<DeliveryRow>> KitchenQueueAsync(int hubId) =>                          // FR40: own hub only
        Map(db.Set<Order>().Where(o => o.HubId == hubId && Kitchen.Contains(o.Status)));

    public Task<List<DeliveryRow>> ReadyBoardAsync() =>
        Map(db.Set<Order>().Where(o => o.Status == OrderStatus.Ready && o.ShipperId == null));

    public async Task<DeliveryRow?> ActiveForShipperAsync(string shipperId) =>
        (await Map(db.Set<Order>().Where(o => o.ShipperId == shipperId && (o.Status == OrderStatus.Ready || o.Status == OrderStatus.OutForDelivery)))).FirstOrDefault();

    public async Task<DeliveryRow?> GetAsync(int orderId) => (await Map(db.Set<Order>().Where(o => o.Id == orderId))).FirstOrDefault();

    public Task<List<DeliveryRow>> HistoryAsync(int? hubId, string? shipperId, OrderStatus? status)   // FR48
    {
        var q = db.Set<Order>().AsQueryable();
        if (hubId is not null) q = q.Where(o => o.HubId == hubId);
        if (!string.IsNullOrEmpty(shipperId)) q = q.Where(o => o.ShipperId == shipperId);
        if (status is not null) q = q.Where(o => o.Status == status);
        return Map(q.OrderByDescending(o => o.PlacedAt).Take(200));
    }

    public async Task<DeliveryResult> ClaimAsync(int orderId, string shipperId)
    {
        if (await ActiveForShipperAsync(shipperId) is not null) return new(false, "Err.ShipperBusy");          // one active order per shipper
        // Atomic: only the first claim updates a row; a second claim finds ShipperId already set and updates 0 rows (NFR5).
        var rows = await db.Set<Order>().Where(o => o.Id == orderId && o.Status == OrderStatus.Ready && o.ShipperId == null)
                                  .ExecuteUpdateAsync(s => s.SetProperty(o => o.ShipperId, shipperId));
        return rows == 1 ? new(true) : new(false, "Err.OrderUpdated");
    }

    public async Task<DeliveryResult> AssignAsync(int orderId, string shipperId)
    {
        var rows = await db.Set<Order>().Where(o => o.Id == orderId && o.Status == OrderStatus.Ready)
                                  .ExecuteUpdateAsync(s => s.SetProperty(o => o.ShipperId, shipperId));
        return rows == 1 ? new(true) : new(false, "Err.OrderUpdated");
    }

    public async Task<DeliveryResult> DeliverAsync(int orderId, string shipperId, bool cashConfirmed)
    {
        var o = await GetAsync(orderId);
        if (o is null || o.ShipperId != shipperId) return new(false, "Err.NotAssignedShipper");
        if (o.IsCod)
        {
            if (!cashConfirmed) return new(false, "Err.CashNotConfirmed");                                       // BR14 / FR44
            var cash = await payments.ConfirmCashAsync(orderId, o.Total);
            if (!cash.Success) return new(false, cash.ErrorKey);
        }
        return await transitions.ChangeStatusAsync(orderId, OrderStatus.Delivered, Roles.Shipper, shipperId, null);
    }
}

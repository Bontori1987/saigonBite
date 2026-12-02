// ---------------------------------------------------------------------------
// UC6 Deliveries (owner 523K0043, M3). FR40-FR48, BR14-BR16.
// Ported from M3's branch onto the shared skeleton: AppDbContext, int user ids (USERS) and M1's
// OrderStateMachine, which stays the only copy of the lifecycle table (BR15).
// ---------------------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using SaigonBite.Business.Common;
using SaigonBite.Business.Payments;
using SaigonBite.Data;
using SaigonBite.Data.Entities;
using SaigonBite.Domain.Orders;
using DomainActorRole = SaigonBite.Domain.Orders.ActorRole;
using DomainOrderStatus = SaigonBite.Domain.Orders.OrderStatus;
using OrderStatus = SaigonBite.Data.Entities.OrderStatus;
using PaymentMethod = SaigonBite.Data.Entities.PaymentMethod;

namespace SaigonBite.Business.Deliveries;

public sealed record DeliveryRow(int OrderId, string Code, int HubId, OrderStatus Status, DateTime PlacedAt, decimal Total,
                                 PaymentMethod Method, string Address, int? ShipperId, string? ShipperName, string? Note)
{
    public bool IsCod => Method == PaymentMethod.COD;
}

/// <summary>
/// The ONLY way to change an order's status from the kitchen, shipper and admin screens (FR46).
/// The rules themselves (edge exists, actor allowed, BR14 cash guard) are M1's OrderStateMachine, so there is one
/// copy of the rule table. This class adds what a database needs around it:
///   - the reason rule (TransitionReasonRules: FR41, FR42, FR45);
///   - an atomic "UPDATE ... WHERE Status = from", so two people acting at once cannot both win (NFR5);
///   - the history row (FR47), the cancel reason or delivery note, and the refund on Cancelled or Failed (BR16),
///     all in ONE transaction: if the refund fails, the status change is rolled back.
/// </summary>
public interface IOrderTransitionService
{
    Task<ServiceResult> ChangeStatusAsync(int orderId, OrderStatus to, Actor actor, string? reason);
}

public interface IDeliveryService
{
    Task<IReadOnlyList<DeliveryRow>> KitchenQueueAsync(int hubId);
    Task<IReadOnlyList<DeliveryRow>> ReadyBoardAsync();
    Task<DeliveryRow?> ActiveForShipperAsync(int shipperId);
    Task<DeliveryRow?> GetAsync(int orderId);
    Task<PagedList<DeliveryRow>> HistoryAsync(int? hubId, int? shipperId, OrderStatus? status, int page, int pageSize);
    Task<ServiceResult> ClaimAsync(int orderId, int shipperId);                      // FR43: first claim wins
    Task<ServiceResult> AssignAsync(int orderId, int shipperId);                     // FR43: Admin assign / reassign while Ready
    Task<ServiceResult> PickUpAsync(int orderId, int shipperId);                     // Ready -> OutForDelivery
    Task<ServiceResult> DeliverAsync(int orderId, int shipperId, bool cashConfirmed); // FR44
    Task<ServiceResult> FailAsync(int orderId, int shipperId, string? note);          // FR45
    Task<IReadOnlyList<ShipperOption>> ShippersAsync();
}

public sealed record ShipperOption(int Id, string Name);

public sealed class OrderTransitionService : IOrderTransitionService
{
    private readonly AppDbContext _db;
    private readonly IPaymentService _payments;
    private readonly IClock _clock;

    public OrderTransitionService(AppDbContext db, IPaymentService payments, IClock clock)
    {
        _db = db;
        _payments = payments;
        _clock = clock;
    }

    public async Task<ServiceResult> ChangeStatusAsync(int orderId, OrderStatus to, Actor actor, string? reason)
    {
        var order = await _db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == orderId);
        if (order is null) return ServiceResult.Fail("", "Err.NotFound");
        var from = order.Status;
        var cleanReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();

        var role = Enum.Parse<DomainActorRole>(actor.Role.ToString());
        var target = Enum.Parse<DomainOrderStatus>(to.ToString());

        var decision = OrderStateMachine.Transition(Enum.Parse<DomainOrderStatus>(from.ToString()), target, role,
                                                    order.PaymentMethod.ToDomain(), order.IsCashCollected);
        if (!decision.IsAllowed) return ServiceResult.Fail("", ErrorKeyFor(decision.Reason));
        if (TransitionReasonRules.RequiresReason(target, role) && cleanReason is null) return ServiceResult.Fail("", "Err.ReasonRequired");

        await using var tx = await _db.Database.BeginTransactionAsync();

        var match = _db.Orders.Where(o => o.Id == orderId && o.Status == from);            // only matches the state we validated
        var rows = to switch
        {
            OrderStatus.Cancelled => await match.ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, to).SetProperty(o => o.CancelReason, cleanReason)),
            OrderStatus.Failed    => await match.ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, to).SetProperty(o => o.DeliveryNote, cleanReason)),
            _                     => await match.ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, to)),
        };
        if (rows != 1) return ServiceResult.Fail("", "Err.OrderUpdated");                 // someone else moved it first; tx rolls back on dispose

        _db.StatusHistory.Add(new OrderStatusHistory { OrderId = orderId, FromStatus = from, ToStatus = to, ActorId = actor.Id, At = _clock.Now, Reason = cleanReason });
        await _db.SaveChangesAsync();

        if (to is OrderStatus.Cancelled or OrderStatus.Failed)                            // BR16: full refund of an online payment; COD has nothing to refund
        {
            var refund = await _payments.RefundFullAsync(orderId);
            if (!refund.Success) return ServiceResult.Fail("", refund.ErrorKey ?? "Err.RefundFailed");   // rolled back: no Cancelled while the money is still held
        }

        await tx.CommitAsync();
        return ServiceResult.Ok();
    }

    // The state machine's TransitionResult carries an English message, not a key. Map the kinds of denial to resource keys.
    private static string ErrorKeyFor(string? message) =>
        message is null                           ? "Err.InvalidTransition"
        : message.StartsWith("Cash on delivery")  ? "Err.CashNotConfirmed"
        : message.Contains("may not move")        ? "Err.WrongActor"
        :                                           "Err.InvalidTransition";
}

public sealed class DeliveryService : IDeliveryService
{
    private static readonly OrderStatus[] Kitchen = { OrderStatus.Placed, OrderStatus.Confirmed, OrderStatus.Preparing, OrderStatus.Ready };

    private readonly AppDbContext _db;
    private readonly IOrderTransitionService _transitions;
    private readonly IPaymentService _payments;

    public DeliveryService(AppDbContext db, IOrderTransitionService transitions, IPaymentService payments)
    {
        _db = db;
        _transitions = transitions;
        _payments = payments;
    }

    private async Task<IReadOnlyList<DeliveryRow>> Map(IQueryable<Order> q)
    {
        var rows = await q.AsNoTracking()
            .Select(o => new
            {
                o.Id, o.Code, o.HubId, o.Status, o.PlacedAt, o.RoundedTotal, o.PaymentMethod, o.ShipperId,
                Street = o.Address!.StreetOrHotel, Room = o.Address.RoomNumber,
                ShipperName = o.Shipper != null ? o.Shipper.FullName : null,
                Note = o.CancelReason ?? o.DeliveryNote
            }).ToListAsync();
        return rows.Select(o => new DeliveryRow(o.Id, o.Code, o.HubId, o.Status, o.PlacedAt, o.RoundedTotal, o.PaymentMethod,
            string.IsNullOrWhiteSpace(o.Room) ? o.Street : $"{o.Street}, {o.Room}", o.ShipperId, o.ShipperName, o.Note)).ToList();
    }

    public async Task<IReadOnlyList<DeliveryRow>> KitchenQueueAsync(int hubId) =>                  // FR40: own hub only
        await Map(_db.Orders.Where(o => o.HubId == hubId && Kitchen.Contains(o.Status)).OrderBy(o => o.PlacedAt));

    public async Task<IReadOnlyList<DeliveryRow>> ReadyBoardAsync() =>
        await Map(_db.Orders.Where(o => o.Status == OrderStatus.Ready && o.ShipperId == null).OrderBy(o => o.PlacedAt));

    public async Task<DeliveryRow?> ActiveForShipperAsync(int shipperId) =>
        (await Map(_db.Orders.Where(o => o.ShipperId == shipperId && (o.Status == OrderStatus.Ready || o.Status == OrderStatus.OutForDelivery)))).FirstOrDefault();

    public async Task<DeliveryRow?> GetAsync(int orderId) => (await Map(_db.Orders.Where(o => o.Id == orderId))).FirstOrDefault();

    /// <summary>
    /// FR48: delivery history, one page at a time.
    ///
    /// This is the list that most needed paging. It reads ORDERS, which the demo seed alone fills
    /// with about a thousand rows and which only grows; the old Take(200) kept the page from being
    /// endless but also meant the Admin could never reach order 201. Counting and cutting in SQL
    /// replaces both problems with a page number.
    /// </summary>
    public async Task<PagedList<DeliveryRow>> HistoryAsync(int? hubId, int? shipperId, OrderStatus? status,
                                                           int page, int pageSize)
    {
        var q = _db.Orders.AsQueryable();
        if (hubId is not null) q = q.Where(o => o.HubId == hubId);
        if (shipperId is not null) q = q.Where(o => o.ShipperId == shipperId);
        if (status is not null) q = q.Where(o => o.Status == status);

        var total = await q.CountAsync();

        pageSize = PageInfo.CleanSize(pageSize);
        page = PageInfo.CleanPage(page);
        var info = new PageInfo(page, pageSize, total);
        if (page > info.TotalPages) info = info with { Page = info.TotalPages };

        var rows = await Map(q.OrderByDescending(o => o.PlacedAt)
                              .Skip((info.Page - 1) * info.PageSize)
                              .Take(info.PageSize));

        return new PagedList<DeliveryRow>(rows, info);
    }

    public async Task<IReadOnlyList<ShipperOption>> ShippersAsync() =>
        await _db.Staff.AsNoTracking().Where(s => s.Role == UserRole.Shipper && s.IsActive).OrderBy(s => s.FullName)
            .Select(s => new ShipperOption(s.Id, s.FullName)).ToListAsync();

    public async Task<ServiceResult> ClaimAsync(int orderId, int shipperId)
    {
        if (await ActiveForShipperAsync(shipperId) is not null) return ServiceResult.Fail("", "Err.ShipperBusy");   // one active order per shipper
        // Atomic: only the first claim updates a row; a second claim finds ShipperId already set and updates 0 rows (NFR5).
        var rows = await _db.Orders.Where(o => o.Id == orderId && o.Status == OrderStatus.Ready && o.ShipperId == null)
                                   .ExecuteUpdateAsync(s => s.SetProperty(o => o.ShipperId, (int?)shipperId));
        return rows == 1 ? ServiceResult.Ok() : ServiceResult.Fail("", "Err.OrderUpdated");
    }

    public async Task<ServiceResult> AssignAsync(int orderId, int shipperId)
    {
        if (!await _db.Staff.AnyAsync(s => s.Id == shipperId && s.Role == UserRole.Shipper && s.IsActive)) return ServiceResult.Fail("", "Err.NotFound");
        var rows = await _db.Orders.Where(o => o.Id == orderId && o.Status == OrderStatus.Ready)
                                   .ExecuteUpdateAsync(s => s.SetProperty(o => o.ShipperId, (int?)shipperId));
        return rows == 1 ? ServiceResult.Ok() : ServiceResult.Fail("", "Err.OrderUpdated");
    }

    public async Task<ServiceResult> PickUpAsync(int orderId, int shipperId)
    {
        var o = await GetAsync(orderId);
        if (o is null || o.ShipperId != shipperId) return ServiceResult.Fail("", "Err.NotAssignedShipper");
        return await _transitions.ChangeStatusAsync(orderId, OrderStatus.OutForDelivery, new Actor(shipperId, UserRole.Shipper), null);
    }

    public async Task<ServiceResult> DeliverAsync(int orderId, int shipperId, bool cashConfirmed)
    {
        var o = await GetAsync(orderId);
        if (o is null || o.ShipperId != shipperId) return ServiceResult.Fail("", "Err.NotAssignedShipper");
        if (o.IsCod)
        {
            if (!cashConfirmed) return ServiceResult.Fail("", "Err.CashNotConfirmed");                          // BR14 / FR44
            var cash = await _payments.ConfirmCashAsync(orderId, o.Total);
            if (!cash.Success) return ServiceResult.Fail("", cash.ErrorKey ?? "Err.CashMismatch");
        }
        return await _transitions.ChangeStatusAsync(orderId, OrderStatus.Delivered, new Actor(shipperId, UserRole.Shipper), null);
    }

    public async Task<ServiceResult> FailAsync(int orderId, int shipperId, string? note)
    {
        if (string.IsNullOrWhiteSpace(note)) return ServiceResult.Fail("", "Err.ReasonRequired");
        var o = await GetAsync(orderId);
        if (o is null || o.ShipperId != shipperId) return ServiceResult.Fail("", "Err.NotAssignedShipper");
        return await _transitions.ChangeStatusAsync(orderId, OrderStatus.Failed, new Actor(shipperId, UserRole.Shipper), note.Trim());
    }
}

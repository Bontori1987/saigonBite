using Microsoft.EntityFrameworkCore;
using SaigonBite.Web.Payments;

namespace SaigonBite.Web.Services.Delivery;

/// <summary>
/// The ONLY way to change an order's status (FR46). UC6 screens and UC1 (customer cancel) both call this.
///
/// The rules themselves (edge exists, actor allowed, BR14 cash guard) are Nhi's OrderStateMachine.Transition,
/// so there is one copy of the rule table. This class adds what a database needs around it:
///   - the reason rule (TransitionReasonRules: FR41, FR42, FR45);
///   - an atomic "UPDATE ... WHERE Status = from", so two people acting at once cannot both win (NFR5);
///   - the history row (FR47), the cancel reason / delivery note, and the refund on Cancelled or Failed (BR16),
///     all in ONE transaction: if the refund fails, the status change is rolled back.
/// </summary>
public sealed class OrderTransitionService(SaigonBiteDbContext db, IPaymentService payments) : IOrderTransitionService
{
    public async Task<DeliveryResult> ChangeStatusAsync(int orderId, OrderStatus to, string actorRole, string actorUserId, string? reason)
    {
        if (!Enum.TryParse<ActorRole>(actorRole, out var actor)) return new(false, "Err.WrongActor");

        // Untracked copy: the state machine mutates it, and we write the result ourselves in the transaction below.
        var order = await db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == orderId);
        if (order is null) return new(false, "Err.NotFound");
        var from = order.Status;

        var cleanReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();

        var check = OrderStateMachine.Transition(order, to, actor, cleanReason);
        if (!check.IsAllowed) return new(false, ErrorKeyFor(check.Reason));            // order unchanged, no history row
        if (TransitionReasonRules.RequiresReason(to, actor) && cleanReason is null) return new(false, "Err.ReasonRequired");

        var history = order.StatusHistory.Last();                                       // the row the state machine just built

        await using var tx = await db.Database.BeginTransactionAsync();

        var target = db.Orders.Where(o => o.Id == orderId && o.Status == from);        // only matches the state we validated
        var rows = to switch
        {
            OrderStatus.Cancelled => await target.ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, to).SetProperty(o => o.CancelReason, cleanReason)),
            OrderStatus.Failed    => await target.ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, to).SetProperty(o => o.DeliveryNote, cleanReason)),
            _                     => await target.ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, to)),
        };
        if (rows != 1) return new(false, "Err.OrderUpdated");                          // someone else moved it first; tx rolls back on dispose

        db.OrderStatusHistories.Add(new OrderStatusHistory
        {
            OrderId = orderId, FromStatus = history.FromStatus, ToStatus = history.ToStatus,
            Actor = history.Actor, ChangedAt = history.ChangedAt, Reason = history.Reason
        });
        await db.SaveChangesAsync();

        if (to is OrderStatus.Cancelled or OrderStatus.Failed)                         // BR16: full refund of an online payment; COD has nothing to refund
        {
            var refund = await payments.RefundFullAsync(orderId);
            if (!refund.Success) return new(false, refund.ErrorKey ?? "Err.RefundFailed");   // rolled back: no Cancelled while the money is still held
        }

        await tx.CommitAsync();
        return new(true);
    }

    // Nhi's TransitionResult carries an English message, not a key. Map the three kinds of denial to resource keys.
    private static string ErrorKeyFor(string? message) =>
        message is null                                   ? "Err.InvalidTransition"
        : message.StartsWith("Cash on delivery")          ? "Err.CashNotConfirmed"
        : message.Contains("may not move")                ? "Err.WrongActor"
        :                                                   "Err.InvalidTransition";
}

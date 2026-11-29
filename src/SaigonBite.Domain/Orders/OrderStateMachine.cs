// ---------------------------------------------------------------------------
// Version  : 2.0  (29 Nov 2026, M1 (Hua Thuc Nhi))
// Changed  : Transition takes the four values it actually reads instead of an
//            Order entity, and no longer mutates anything. The caller in the
//            business layer applies the change and writes the history row.
//            Two consequences worth stating: SaigonBite.Domain now contains no
//            persistence type at all (section 2.5), and "a refused transition
//            changes nothing" is guaranteed by the signature rather than by a
//            test, because there is nothing here that could be changed.
// Previous : 1.0 (28 Nov 2026, M1)
// ---------------------------------------------------------------------------

using SaigonBite.Domain.Pricing;

namespace SaigonBite.Domain.Orders;

/// <summary>
/// BR15, enforced in the business layer rather than in the UI (FR46, NFR2a).
///
/// Three things are checked, in this order, and each one has its own test:
///   1. the edge exists in the table below        - S-01 to S-05
///   2. the actor is allowed on that edge         - S-06
///   3. the BR14 cash guard on Delivered          - S-07, S-08
///
/// Hiding a button in a Razor view satisfies none of these. The tests call this method
/// directly, with no controller involved, which is the evidence that the rule lives here.
/// </summary>
public static class OrderStateMachine
{
    private sealed record Edge(OrderStatus From, OrderStatus To, ActorRole[] Actors);

    /// <summary>
    /// Specification section 2.C, plus FR42 (an Admin may cancel a Confirmed order).
    /// Delivered, Cancelled and Failed are on the left of no edge at all: they are terminal,
    /// so they are simply absent as a From value.
    /// </summary>
    private static readonly Edge[] Allowed =
    {
        new(OrderStatus.Placed,         OrderStatus.Confirmed,
            new[] { ActorRole.KitchenStaff }),

        new(OrderStatus.Placed,         OrderStatus.Cancelled,
            new[] { ActorRole.Customer, ActorRole.KitchenStaff }),   // kitchen must give a reason

        new(OrderStatus.Confirmed,      OrderStatus.Preparing,
            new[] { ActorRole.KitchenStaff }),

        new(OrderStatus.Confirmed,      OrderStatus.Cancelled,
            new[] { ActorRole.Customer, ActorRole.Admin }),          // FR39, FR42

        new(OrderStatus.Preparing,      OrderStatus.Ready,
            new[] { ActorRole.KitchenStaff }),

        new(OrderStatus.Ready,          OrderStatus.OutForDelivery,
            new[] { ActorRole.Shipper }),                            // assigned shipper, FR43

        new(OrderStatus.OutForDelivery, OrderStatus.Delivered,
            new[] { ActorRole.Shipper }),                            // COD guard below, FR44

        new(OrderStatus.OutForDelivery, OrderStatus.Failed,
            new[] { ActorRole.Shipper })                             // FR45
    };

    /// <summary>
    /// Decides whether an order may move from <paramref name="from"/> to
    /// <paramref name="target"/>. It changes nothing: on Allow the caller writes the new status
    /// and appends the ORDER_STATUS_HISTORY row (FR47), and on Deny the caller writes nothing.
    /// </summary>
    /// <param name="paymentMethod">Needed only by the BR14 cash guard.</param>
    /// <param name="isCashCollected">
    /// Whether a shipper has confirmed cash equal to the rounded total (BR14, FR44).
    /// Ignored for every method other than cash on delivery.
    /// </param>
    public static TransitionResult Transition(
        OrderStatus from,
        OrderStatus target,
        ActorRole actor,
        PaymentMethod paymentMethod,
        bool isCashCollected)
    {
        // 1. Does the edge exist at all?
        Edge? edge = null;
        foreach (var candidate in Allowed)
        {
            if (candidate.From == from && candidate.To == target)
            {
                edge = candidate;
                break;
            }
        }

        if (edge is null)
            return TransitionResult.Deny(
                $"{from} cannot move to {target}: that transition is not in the order lifecycle.");

        // 2. Is this actor allowed on that edge?
        if (Array.IndexOf(edge.Actors, actor) < 0)
            return TransitionResult.Deny(
                $"{actor} may not move an order from {from} to {target}.");

        // 3. BR14: a COD order is not delivered until the cash is confirmed.
        if (target == OrderStatus.Delivered &&
            paymentMethod == PaymentMethod.CashOnDelivery &&
            !isCashCollected)
            return TransitionResult.Deny(
                "Cash on delivery: confirm the collected cash before marking the order delivered.");

        return TransitionResult.Allow();
    }
}

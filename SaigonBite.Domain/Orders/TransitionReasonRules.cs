namespace SaigonBite.Domain.Orders;

/// <summary>
/// Reason rules that sit beside Nhi's OrderStateMachine (which checks edge, actor and the BR14 cash guard).
/// A written reason is required when Kitchen Staff or Admin cancel (FR41, FR42) and for Failed (FR45).
/// A Customer cancelling their own order (FR39) needs no reason.
/// </summary>
public static class TransitionReasonRules
{
    public static bool RequiresReason(OrderStatus target, ActorRole actor) =>
        target == OrderStatus.Failed || (target == OrderStatus.Cancelled && actor != ActorRole.Customer);
}

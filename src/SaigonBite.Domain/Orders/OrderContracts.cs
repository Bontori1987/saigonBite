// ---------------------------------------------------------------------------
// Version  : 2.0  (29 Nov 2026, M1 (Hua Thuc Nhi))
// Changed  : Entities removed. Order, OrderLine and OrderStatusHistory now live
//            in SaigonBite.Data.Entities (M2), which is the single persistence
//            model for the team. What stays here is what the business rules
//            need and nothing else: the lifecycle states, the actor roles and
//            the result type the state machine returns.
// Previous : 1.1 (29 Nov 2026, M1)
// ---------------------------------------------------------------------------

namespace SaigonBite.Domain.Orders;

/// <summary>
/// The eight states of the order lifecycle, specification section 2.C (BR15).
///
/// SaigonBite.Data.Entities declares an OrderStatus of its own for the ORDERS column. The two
/// are deliberately separate: this one belongs to the rules and must not change because a
/// database column changed, and the persistence one must not change because a rule changed.
/// The business layer maps between them in one place.
/// </summary>
public enum OrderStatus
{
    Placed, Confirmed, Preparing, Ready, OutForDelivery, Delivered, Cancelled, Failed
}

/// <summary>Who is attempting a transition (BR15, FR46).</summary>
public enum ActorRole { Customer, KitchenStaff, Shipper, Admin }

/// <summary>
/// The answer the state machine gives. It carries a reason so the controller can show the
/// customer why a move was refused rather than silently hiding a button (FR46).
/// </summary>
public sealed record TransitionResult(bool IsAllowed, string? Reason)
{
    public static TransitionResult Allow()             => new(true, null);
    public static TransitionResult Deny(string reason) => new(false, reason);
}

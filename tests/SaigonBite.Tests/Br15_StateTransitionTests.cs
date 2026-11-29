// ---------------------------------------------------------------------------
// Version  : 2.0  (29 Nov 2026, M1 (Hua Thuc Nhi))
// Changed  : Calls the value-based Transition instead of building an Order
//            entity. The old "the order must not have moved" and "no history
//            row may be written" assertions are gone because there is no longer
//            anything the method could move or write: that guarantee is now
//            structural. The nine test IDs and what each one proves are
//            unchanged, so section 3.4.3 of the report still matches.
// Previous : 1.1 (29 Nov 2026, M1)
// ---------------------------------------------------------------------------

using SaigonBite.Domain.Orders;
using SaigonBite.Domain.Pricing;
using Xunit;

namespace SaigonBite.Tests;

/// <summary>
/// BR15 order lifecycle (FR46) and the BR14 cash guard on delivery (FR44).
///
/// These call the business layer directly, with no controller and no view, which is the
/// evidence that the rule lives in the domain rather than in a hidden button (NFR2a).
///
/// S-01 to S-06 are exactly the six rejections named in the FR46 Check in Part 1 section 1.3.9.
/// S-06 is a role guard rather than a missing edge: the transition exists, but only for the
/// Shipper. S-07 is a condition guard: edge and actor are both right, and BR14 still blocks it.
/// </summary>
public class Br15_StateTransitionTests
{
    [Theory(DisplayName = "BR15 invalid transitions are rejected by the business layer")]
    [InlineData("S-01", OrderStatus.Delivered,      OrderStatus.Preparing, ActorRole.KitchenStaff)]
    [InlineData("S-02", OrderStatus.Cancelled,      OrderStatus.Confirmed, ActorRole.KitchenStaff)]
    [InlineData("S-03", OrderStatus.Preparing,      OrderStatus.Cancelled, ActorRole.Customer)]
    [InlineData("S-04", OrderStatus.Ready,          OrderStatus.Delivered, ActorRole.Shipper)]
    [InlineData("S-05", OrderStatus.Placed,         OrderStatus.Ready,     ActorRole.KitchenStaff)]
    [InlineData("S-06", OrderStatus.OutForDelivery, OrderStatus.Delivered, ActorRole.KitchenStaff)]
    public void Invalid_transition_is_rejected(
        string testId, OrderStatus from, OrderStatus to, ActorRole actor)
    {
        var result = OrderStateMachine.Transition(
            from, to, actor, PaymentMethod.MoMo, isCashCollected: false);

        Assert.False(result.IsAllowed);
        Assert.False(string.IsNullOrWhiteSpace(result.Reason));   // the refusal must be explainable
    }

    [Fact(DisplayName = "S-07 a COD order cannot be delivered before cash is confirmed")]
    public void S07_cod_requires_cash_confirmation()
    {
        var result = OrderStateMachine.Transition(
            OrderStatus.OutForDelivery, OrderStatus.Delivered, ActorRole.Shipper,
            PaymentMethod.CashOnDelivery, isCashCollected: false);

        Assert.False(result.IsAllowed);
    }

    [Fact(DisplayName = "S-08 the same transition succeeds once cash is confirmed")]
    public void S08_cod_delivers_after_cash_is_confirmed()
    {
        var result = OrderStateMachine.Transition(
            OrderStatus.OutForDelivery, OrderStatus.Delivered, ActorRole.Shipper,
            PaymentMethod.CashOnDelivery, isCashCollected: true);

        Assert.True(result.IsAllowed);
    }

    [Fact(DisplayName = "S-09 an online-paid order is delivered without a cash confirmation")]
    public void S09_online_paid_order_needs_no_cash_confirmation()
    {
        // isCashCollected stays false on purpose: it is irrelevant for an online payment,
        // and S-08 above would pass for the wrong reason if the guard ignored the method.
        var result = OrderStateMachine.Transition(
            OrderStatus.OutForDelivery, OrderStatus.Delivered, ActorRole.Shipper,
            PaymentMethod.MoMo, isCashCollected: false);

        Assert.True(result.IsAllowed);
    }
}

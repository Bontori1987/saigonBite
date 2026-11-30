using SaigonBite.Domain.Orders;
using Xunit;

namespace SaigonBite.Tests.Orders;

/// <summary>FR41, FR42, FR45: when a written reason is mandatory. Edges and actors are covered by Br15_StateTransitionTests.</summary>
public class TransitionReasonRulesTests
{
    [Theory]
    [InlineData(OrderStatus.Cancelled, ActorRole.KitchenStaff, true)]   // FR41 reject
    [InlineData(OrderStatus.Cancelled, ActorRole.Admin,        true)]   // FR42 admin cancel
    [InlineData(OrderStatus.Failed,    ActorRole.Shipper,      true)]   // FR45 failed delivery note
    [InlineData(OrderStatus.Cancelled, ActorRole.Customer,     false)]  // FR39 customer cancel
    [InlineData(OrderStatus.Confirmed, ActorRole.KitchenStaff, false)]
    [InlineData(OrderStatus.Preparing, ActorRole.KitchenStaff, false)]
    [InlineData(OrderStatus.Ready,     ActorRole.KitchenStaff, false)]
    [InlineData(OrderStatus.OutForDelivery, ActorRole.Shipper, false)]
    [InlineData(OrderStatus.Delivered, ActorRole.Shipper,      false)]
    public void Reason_is_required_only_where_the_report_says(OrderStatus target, ActorRole actor, bool expected)
        => Assert.Equal(expected, TransitionReasonRules.RequiresReason(target, actor));

    // The full legal path still works through Nhi's machine, so the service can rely on it.
    [Fact]
    public void Happy_path_walks_through_the_branch_state_machine()
    {
        var order = new Order { Status = OrderStatus.Placed, PaymentMethod = SaigonBite.Domain.Pricing.PaymentMethod.MoMo };
        Assert.True(OrderStateMachine.Transition(order, OrderStatus.Confirmed, ActorRole.KitchenStaff).IsAllowed);
        Assert.True(OrderStateMachine.Transition(order, OrderStatus.Preparing, ActorRole.KitchenStaff).IsAllowed);
        Assert.True(OrderStateMachine.Transition(order, OrderStatus.Ready, ActorRole.KitchenStaff).IsAllowed);
        Assert.True(OrderStateMachine.Transition(order, OrderStatus.OutForDelivery, ActorRole.Shipper).IsAllowed);
        Assert.True(OrderStateMachine.Transition(order, OrderStatus.Delivered, ActorRole.Shipper).IsAllowed);
        Assert.Equal(5, order.StatusHistory.Count);                      // one history row per transition (FR47)
    }
}

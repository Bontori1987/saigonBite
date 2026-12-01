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

    // The full legal path still works through M1's machine, so the delivery service can rely on it.
    [Fact]
    public void Happy_path_walks_through_the_state_machine()
    {
        var pay = SaigonBite.Domain.Pricing.PaymentMethod.MoMo;
        var path = new[]
        {
            (OrderStatus.Placed, OrderStatus.Confirmed, ActorRole.KitchenStaff),
            (OrderStatus.Confirmed, OrderStatus.Preparing, ActorRole.KitchenStaff),
            (OrderStatus.Preparing, OrderStatus.Ready, ActorRole.KitchenStaff),
            (OrderStatus.Ready, OrderStatus.OutForDelivery, ActorRole.Shipper),
            (OrderStatus.OutForDelivery, OrderStatus.Delivered, ActorRole.Shipper)
        };
        foreach (var (from, to, actor) in path)
            Assert.True(OrderStateMachine.Transition(from, to, actor, pay, isCashCollected: false).IsAllowed, $"{from} -> {to}");
    }
}

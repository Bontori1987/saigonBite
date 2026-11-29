using SaigonBite.Domain.Payments;
using Xunit;

namespace SaigonBite.Tests.Payments;

public class PaymentStrategyTests
{
    private sealed class FakeGateway(bool approve = true) : IMockPaymentGateway
    {
        public PaymentResult Process(PaymentMethod m, PaymentRequest r) =>
            approve ? PaymentResult.Paid($"T-{m}-{r.OrderId}") : PaymentResult.Declined("Err.PaymentDeclined");
        public RefundResult Refund(string reference, decimal amount) => RefundResult.Done("R-" + reference, amount);
    }

    private static PaymentStrategyResolver Resolver(bool approve = true)
    {
        var gw = new FakeGateway(approve);
        var opt = new PaymentOptions();
        IPaymentStrategy[] all = [new MoMoPayment(gw), new VnPayPayment(gw), new ApplePayPayment(gw), new PayPalPayment(gw), new CodPayment(opt)];
        return new PaymentStrategyResolver(all);
    }

    [Fact] public void Local_customer_gets_MoMo_VnPay_Cod() =>
        Assert.Equal([PaymentMethod.MoMo, PaymentMethod.VnPay, PaymentMethod.Cod], Resolver().MethodsFor(CustomerType.Local));

    [Fact] public void Tourist_gets_ApplePay_PayPal_Cod() =>
        Assert.Equal([PaymentMethod.ApplePay, PaymentMethod.PayPal, PaymentMethod.Cod], Resolver().MethodsFor(CustomerType.Tourist));

    [Theory]
    [InlineData(PaymentMethod.MoMo, CustomerType.Tourist)]
    [InlineData(PaymentMethod.VnPay, CustomerType.Tourist)]
    [InlineData(PaymentMethod.ApplePay, CustomerType.Local)]
    [InlineData(PaymentMethod.PayPal, CustomerType.Local)]
    public void BR13_forged_method_is_rejected(PaymentMethod m, CustomerType c) =>
        Assert.Throws<InvalidPaymentMethodException>(() => Resolver().Resolve(m, c));

    [Theory]
    [InlineData(1_000_000, true)]     // boundary: allowed (BR14 is inclusive)
    [InlineData(1_000_001, false)]    // boundary: rejected
    [InlineData(0, false)]
    public void BR14_cod_limit(decimal amount, bool ok)
    {
        var r = Resolver().Resolve(PaymentMethod.Cod, CustomerType.Local).Charge(new PaymentRequest(1, amount, CustomerType.Local));
        Assert.Equal(ok, r.Success);
        if (ok) Assert.Equal(PaymentStatus.Pending, r.Status);
    }

    [Fact] public void Online_payment_is_Paid_with_reference()
    {
        var r = Resolver().Resolve(PaymentMethod.MoMo, CustomerType.Local).Charge(new PaymentRequest(7, 205_000, CustomerType.Local));
        Assert.True(r.Success); Assert.Equal(PaymentStatus.Paid, r.Status); Assert.NotNull(r.Reference);
    }

    [Fact] public void Gateway_decline_is_returned()
    {
        var r = Resolver(approve: false).Resolve(PaymentMethod.PayPal, CustomerType.Tourist).Charge(new PaymentRequest(7, 205_000, CustomerType.Tourist));
        Assert.False(r.Success); Assert.Equal("Err.PaymentDeclined", r.ErrorKey);
    }

    [Fact] public void Cod_refund_is_nothing_to_refund() =>
        Assert.Equal(0m, Resolver().Resolve(PaymentMethod.Cod, CustomerType.Local).Refund(null, 100_000).Amount);

    [Fact] public void Online_refund_returns_full_amount()
    {
        var r = Resolver().Resolve(PaymentMethod.MoMo, CustomerType.Local).Refund("T-MoMo-7", 205_000);
        Assert.True(r.Success); Assert.Equal(205_000m, r.Amount);
    }

    [Fact] public void Mock_gateway_switch_declines_everything()
    {
        var gw = new MockPaymentGateway(new MockGatewayOptions { ApproveAll = false });
        Assert.False(gw.Process(PaymentMethod.MoMo, new PaymentRequest(1, 50_000, CustomerType.Local)).Success);
    }
}

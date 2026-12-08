// ---------------------------------------------------------------------------
// Version  : 1.1  (29 Nov 2026, M1 (Hua Thuc Nhi))
// Changed  : Enum members renamed to the Pricing set. Assertions unchanged.
// Previous : 1.0 (29 Nov 2026, M3)
// ---------------------------------------------------------------------------
using SaigonBite.Domain.Payments;
using SaigonBite.Domain.Pricing;
using Xunit;

namespace SaigonBite.Tests.Payments;

/// <summary>
/// M3's payment strategy tests (FR33, FR35, BR13, BR14).
///
/// MERGED: the enum members now read VNPay, CashOnDelivery and ForeignTourist, the names
/// declared once in SaigonBite.Domain.Pricing. The assertions are unchanged.
///
/// These overlap with T-43 to T-49 on purpose: those prove PricingEngine refuses a mismatched
/// method before an order exists, these prove the strategy layer refuses it again at charge
/// time. Two layers, one rule â€” worth saying in section 3.2 so it reads as defence in depth
/// rather than duplication.
/// </summary>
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
        IPaymentStrategy[] all =
        [
            new MoMoPayment(gw), new VnPayPayment(gw), new ApplePayPayment(gw),
            new PayPalPayment(gw), new CodPayment(opt), new ZaloPayPayment(gw)
        ];
        return new PaymentStrategyResolver(all);
    }

    // Change Request (8 Dec 2026): ZaloPay joins the Local set, so the expected list grew by one
    // member. The assertion changed, the five existing payment classes did not (NFR2b).
    [Fact]
    public void Local_customer_gets_MoMo_VnPay_Cod_and_ZaloPay() =>
        Assert.Equal(
            [PaymentMethod.MoMo, PaymentMethod.VNPay, PaymentMethod.CashOnDelivery, PaymentMethod.ZaloPay],
            Resolver().MethodsFor(CustomerType.Local));

    [Fact]
    public void Tourist_gets_ApplePay_PayPal_Cod() =>
        Assert.Equal(
            [PaymentMethod.ApplePay, PaymentMethod.PayPal, PaymentMethod.CashOnDelivery],
            Resolver().MethodsFor(CustomerType.ForeignTourist));

    [Theory]
    [InlineData(PaymentMethod.MoMo, CustomerType.ForeignTourist)]
    [InlineData(PaymentMethod.VNPay, CustomerType.ForeignTourist)]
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
        var r = Resolver()
            .Resolve(PaymentMethod.CashOnDelivery, CustomerType.Local)
            .Charge(new PaymentRequest(1, amount, CustomerType.Local));

        Assert.Equal(ok, r.Success);
        if (ok) Assert.Equal(PaymentStatus.Pending, r.Status);
    }

    [Fact]
    public void Online_payment_is_Paid_with_reference()
    {
        var r = Resolver()
            .Resolve(PaymentMethod.MoMo, CustomerType.Local)
            .Charge(new PaymentRequest(7, 205_000, CustomerType.Local));

        Assert.True(r.Success);
        Assert.Equal(PaymentStatus.Paid, r.Status);
        Assert.NotNull(r.Reference);
    }

    [Fact]
    public void Gateway_decline_is_returned()
    {
        var r = Resolver(approve: false)
            .Resolve(PaymentMethod.PayPal, CustomerType.ForeignTourist)
            .Charge(new PaymentRequest(7, 205_000, CustomerType.ForeignTourist));

        Assert.False(r.Success);
        Assert.Equal("Err.PaymentDeclined", r.ErrorKey);
    }

    [Fact]
    public void Cod_refund_is_nothing_to_refund() =>
        Assert.Equal(0m,
            Resolver().Resolve(PaymentMethod.CashOnDelivery, CustomerType.Local)
                      .Refund(null, 100_000).Amount);

    [Fact]
    public void Online_refund_returns_full_amount()
    {
        var r = Resolver()
            .Resolve(PaymentMethod.MoMo, CustomerType.Local)
            .Refund("T-MoMo-7", 205_000);

        Assert.True(r.Success);
        Assert.Equal(205_000m, r.Amount);
    }

    // ---- Change Request: ZaloPay (FR33, BR13) -----------------------------

    [Fact(DisplayName = "TC-CR-01: a Local Customer may pay by ZaloPay")]
    public void ZaloPay_is_offered_to_a_local_customer()
    {
        var strategy = Resolver().Resolve(PaymentMethod.ZaloPay, CustomerType.Local);

        Assert.Equal(PaymentMethod.ZaloPay, strategy.Method);
        Assert.True(strategy.Charge(new PaymentRequest(1, 205_000, CustomerType.Local)).Success);
        Assert.Contains(PaymentMethod.ZaloPay, Resolver().MethodsFor(CustomerType.Local));
    }

    [Fact(DisplayName = "TC-CR-02: a Foreign Tourist is refused ZaloPay, even on a forged request (BR13)")]
    public void ZaloPay_is_refused_to_a_foreign_tourist()
    {
        Assert.Throws<InvalidPaymentMethodException>(
            () => Resolver().Resolve(PaymentMethod.ZaloPay, CustomerType.ForeignTourist));

        Assert.DoesNotContain(PaymentMethod.ZaloPay, Resolver().MethodsFor(CustomerType.ForeignTourist));
    }

    [Fact]
    public void Mock_gateway_switch_declines_everything()
    {
        var gw = new MockPaymentGateway(new MockGatewayOptions { ApproveAll = false });

        Assert.False(gw.Process(
            PaymentMethod.MoMo,
            new PaymentRequest(1, 50_000, CustomerType.Local)).Success);
    }
}

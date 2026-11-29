// ---------------------------------------------------------------------------
// Version  : 1.1  (29 Nov 2026, M1 (Hua Thuc Nhi))
// Changed  : T-43 to T-45 now exercise PaymentStrategyResolver. T-46 to T-49 stay on PricingEngine.
// Previous : 1.0 (28 Nov 2026, M1)
// ---------------------------------------------------------------------------
using SaigonBite.Domain.Payments;
using SaigonBite.Domain.Pricing;
using Xunit;

namespace SaigonBite.Tests;

/// <summary>
/// BR13 payment eligibility by customer group (FR33) and BR14 the cash limit (FR34).
///
/// The two rules are tested at different layers on purpose, because they live at different
/// layers:
///
///  - BR13 (T-43 to T-45) belongs to PaymentStrategyResolver. Which methods suit which
///    customer type has nothing to do with arithmetic, and the CRC card in Â§2.4.1 assigns the
///    responsibility there. Keeping it out of PricingEngine is what makes NFR2b true.
///
///  - BR14 (T-46 to T-49) stays with PricingEngine, because it is a question about the rounded
///    total and the engine is the only thing that can compute one. CodPayment checks it again
///    at charge time, reading the same PricingPolicy.CashLimit.
///
/// T-47 and T-48 are the pair that matters for BR14: 1,000,400 and 1,000,500 straddle the
/// rounding midpoint, so together they prove the cash check reads the rounded total rather than
/// the raw one. An implementation that checked the raw total would still pass T-46.
/// </summary>
public class Br13_Br14_PaymentTests
{
    /// <summary>
    /// The real five strategies behind a real mock gateway. Resolve() refuses before any charge
    /// is attempted, so no fake gateway is needed for the BR13 cases.
    /// </summary>
    private static PaymentStrategyResolver Resolver()
    {
        var gateway = new MockPaymentGateway(new MockGatewayOptions());
        var options = new PaymentOptions();

        IPaymentStrategy[] strategies =
        [
            new MoMoPayment(gateway),
            new VnPayPayment(gateway),
            new ApplePayPayment(gateway),
            new PayPalPayment(gateway),
            new CodPayment(options)
        ];

        return new PaymentStrategyResolver(strategies);
    }

    [Theory(DisplayName = "BR13 the payment method must match the customer group")]
    [InlineData("T-43", CustomerType.ForeignTourist, PaymentMethod.MoMo,   false)]
    [InlineData("T-44", CustomerType.Local,          PaymentMethod.PayPal, false)]
    [InlineData("T-45", CustomerType.ForeignTourist, PaymentMethod.PayPal, true)]
    public void Payment_method_matches_the_customer_group(
        string testId, CustomerType customer, PaymentMethod method, bool expectAllowed)
    {
        var resolver = Resolver();

        if (expectAllowed)
        {
            var strategy = resolver.Resolve(method, customer);
            Assert.Equal(method, strategy.Method);
        }
        else
        {
            // The server refuses even a forged request â€” it never reaches a gateway.
            Assert.Throws<InvalidPaymentMethodException>(() => resolver.Resolve(method, customer));
        }
    }

    [Theory(DisplayName = "BR14 the COD limit reads the rounded total")]
    [InlineData("T-46", 1_000_000, 1_000_000, 1_000_000, true)]
    [InlineData("T-47", 1_000_400, 1_000_400, 1_000_000, true)]
    [InlineData("T-48", 1_000_500, 1_000_500, 1_001_000, false)]
    public void Cod_limit_boundary(
        string testId, int subtotal, int expectedRaw, int expectedRounded, bool expectAccepted)
    {
        var result = new OrderBuilder()
            .WithSubtotal(subtotal)
            .PayingBy(PaymentMethod.CashOnDelivery)
            .Calculate();

        Assert.Equal(expectAccepted, result.IsAccepted);

        if (expectAccepted)
        {
            Assert.Equal(expectedRaw,     result.Breakdown!.RawTotal);
            Assert.Equal(expectedRounded, result.Breakdown!.RoundedTotal);
        }
        else
        {
            Assert.Equal(RejectionReason.CashLimitExceeded, result.Reason);
        }
    }

    [Fact(DisplayName = "T-49 the cash limit does not restrict non-cash payment")]
    public void T49_non_cod_is_unaffected()
    {
        var result = new OrderBuilder()
            .WithSubtotal(1_000_500m)
            .PayingBy(PaymentMethod.MoMo)
            .Calculate();

        Assert.True(result.IsAccepted);
        Assert.Equal(1_001_000m, result.Breakdown!.RoundedTotal);
    }
}

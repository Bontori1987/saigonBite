// ---------------------------------------------------------------------------
// Version  : 1.1  (29 Nov 2026, M1 (Hua Thuc Nhi))
// Changed  : Enum members renamed to the Pricing set: VNPay, CashOnDelivery, ForeignTourist.
// Previous : 1.0 (29 Nov 2026, M3)
// ---------------------------------------------------------------------------
using SaigonBite.Domain.Pricing;

namespace SaigonBite.Domain.Payments;

// The 5 strategy classes (FR33, FR35, BR13, BR14). Split into one file per class if the team prefers.
//
// MERGED: the enum members now read VNPay, CashOnDelivery and ForeignTourist, which are the
// names declared once in SaigonBite.Domain.Pricing. Nothing else about the design changed.

/// <summary>Named PaymentSets, not "Eligibility", so it cannot clash with the engine's BR13 check.</summary>
internal static class PaymentSets
{
    public static readonly IReadOnlySet<CustomerType> LocalOnly   = new HashSet<CustomerType> { CustomerType.Local };
    public static readonly IReadOnlySet<CustomerType> TouristOnly = new HashSet<CustomerType> { CustomerType.ForeignTourist };
    public static readonly IReadOnlySet<CustomerType> Everyone    = new HashSet<CustomerType> { CustomerType.Local, CustomerType.ForeignTourist };
}

public abstract class SimulatedOnlineStrategy(IMockPaymentGateway gateway) : IPaymentStrategy
{
    public abstract PaymentMethod Method { get; }
    public abstract IReadOnlySet<CustomerType> AllowedFor { get; }

    public PaymentResult Charge(PaymentRequest request) => gateway.Process(Method, request);

    public RefundResult Refund(string? reference, decimal amount) =>
        string.IsNullOrWhiteSpace(reference) ? RefundResult.Failed("Err.NoPaymentReference")
                                             : gateway.Refund(reference, amount);
}

/// <summary>Local Customers only (BR13).</summary>
public sealed class MoMoPayment(IMockPaymentGateway gateway) : SimulatedOnlineStrategy(gateway)
{
    public override PaymentMethod Method => PaymentMethod.MoMo;
    public override IReadOnlySet<CustomerType> AllowedFor => PaymentSets.LocalOnly;
}

/// <summary>Local Customers only (BR13).</summary>
public sealed class VnPayPayment(IMockPaymentGateway gateway) : SimulatedOnlineStrategy(gateway)
{
    public override PaymentMethod Method => PaymentMethod.VNPay;
    public override IReadOnlySet<CustomerType> AllowedFor => PaymentSets.LocalOnly;
}

/// <summary>Foreign Tourists only (BR13).</summary>
public sealed class ApplePayPayment(IMockPaymentGateway gateway) : SimulatedOnlineStrategy(gateway)
{
    public override PaymentMethod Method => PaymentMethod.ApplePay;
    public override IReadOnlySet<CustomerType> AllowedFor => PaymentSets.TouristOnly;
}

/// <summary>Foreign Tourists only (BR13).</summary>
public sealed class PayPalPayment(IMockPaymentGateway gateway) : SimulatedOnlineStrategy(gateway)
{
    public override PaymentMethod Method => PaymentMethod.PayPal;
    public override IReadOnlySet<CustomerType> AllowedFor => PaymentSets.TouristOnly;
}

/// <summary>
/// Both customer types, and only while the rounded total is within the limit (BR14, inclusive).
/// The limit comes from PricingPolicy.CashLimit, so the number is declared once (NFR2a).
/// PricingEngine already refuses an over-limit COD order before one can be created; this is the
/// guard at charge time, not a second definition of the rule.
/// </summary>
public sealed class CodPayment(PaymentOptions options) : IPaymentStrategy
{
    public PaymentMethod Method => PaymentMethod.CashOnDelivery;
    public IReadOnlySet<CustomerType> AllowedFor => PaymentSets.Everyone;

    public PaymentResult Charge(PaymentRequest request) =>
        request.Amount <= 0                     ? PaymentResult.Declined("Err.PaymentAmountInvalid")
      : request.Amount > options.CodLimit       ? PaymentResult.Declined("Err.CodLimit")
      : PaymentResult.Pending();                // cash is confirmed by the shipper later (FR44)

    public RefundResult Refund(string? reference, decimal amount) => RefundResult.NothingToRefund(); // no money was taken online
}

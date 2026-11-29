namespace SaigonBite.Domain.Payments;

// The 5 strategy classes (FR33, FR35, BR13, BR14). Split into one file per class if the team prefers.

// Named PaymentSets (not "Eligibility") so it cannot clash with Nhi's eligibility code.
internal static class PaymentSets
{
    public static readonly IReadOnlySet<CustomerType> LocalOnly   = new HashSet<CustomerType> { CustomerType.Local };
    public static readonly IReadOnlySet<CustomerType> TouristOnly = new HashSet<CustomerType> { CustomerType.Tourist };
    public static readonly IReadOnlySet<CustomerType> Everyone    = new HashSet<CustomerType> { CustomerType.Local, CustomerType.Tourist };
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
    public override PaymentMethod Method => PaymentMethod.VnPay;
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

/// <summary>Both customer types; only when the rounded total is within the limit (BR14, inclusive).</summary>
public sealed class CodPayment(PaymentOptions options) : IPaymentStrategy
{
    public PaymentMethod Method => PaymentMethod.Cod;
    public IReadOnlySet<CustomerType> AllowedFor => PaymentSets.Everyone;

    public PaymentResult Charge(PaymentRequest request) =>
        request.Amount <= 0                     ? PaymentResult.Declined("Err.PaymentAmountInvalid")
      : request.Amount > options.CodLimit       ? PaymentResult.Declined("Err.CodLimit")
      : PaymentResult.Pending();                // cash is confirmed by the shipper later (FR44)

    public RefundResult Refund(string? reference, decimal amount) => RefundResult.NothingToRefund(); // no money was taken online
}

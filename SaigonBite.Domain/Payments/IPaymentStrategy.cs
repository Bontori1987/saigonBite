namespace SaigonBite.Domain.Payments;

/// <summary>Strategy pattern (BR13, BR14, NFR2b): one implementation per payment method.</summary>
public interface IPaymentStrategy
{
    PaymentMethod Method { get; }
    IReadOnlySet<CustomerType> AllowedFor { get; }
    PaymentResult Charge(PaymentRequest request);
    RefundResult Refund(string? reference, decimal amount);
}

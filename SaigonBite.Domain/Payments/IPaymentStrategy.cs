// ---------------------------------------------------------------------------
// Version  : 1.1  (29 Nov 2026, M1 (Hua Thuc Nhi))
// Changed  : PaymentMethod and CustomerType now come from SaigonBite.Domain.Pricing.
// Previous : 1.0 (29 Nov 2026, M3)
// ---------------------------------------------------------------------------
using SaigonBite.Domain.Pricing;

namespace SaigonBite.Domain.Payments;

/// <summary>Strategy pattern (BR13, BR14, NFR2b): one implementation per payment method.</summary>
public interface IPaymentStrategy
{
    PaymentMethod Method { get; }
    IReadOnlySet<CustomerType> AllowedFor { get; }
    PaymentResult Charge(PaymentRequest request);
    RefundResult Refund(string? reference, decimal amount);
}

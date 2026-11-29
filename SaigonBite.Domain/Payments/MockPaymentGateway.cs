// ---------------------------------------------------------------------------
// Version  : 1.1  (29 Nov 2026, M1 (Hua Thuc Nhi))
// Changed  : PaymentMethod now comes from SaigonBite.Domain.Pricing.
// Previous : 1.0 (29 Nov 2026, M3)
// ---------------------------------------------------------------------------
using SaigonBite.Domain.Pricing;

namespace SaigonBite.Domain.Payments;

public interface IMockPaymentGateway
{
    PaymentResult Process(PaymentMethod method, PaymentRequest request);
    RefundResult Refund(string reference, decimal amount);
}

/// <summary>Simulated gateway: no real provider is called (A-03). Behaviour is switched by MockGatewayOptions.</summary>
public sealed class MockPaymentGateway(MockGatewayOptions options) : IMockPaymentGateway
{
    public PaymentResult Process(PaymentMethod method, PaymentRequest request)
    {
        if (request.Amount <= 0) return PaymentResult.Declined("Err.PaymentAmountInvalid");
        if (!options.ApproveAll) return PaymentResult.Declined("Err.PaymentDeclined");
        var reference = $"SIM-{method.ToString().ToUpperInvariant()}-{request.OrderId}-{Guid.NewGuid().ToString("N")[..8]}";
        return PaymentResult.Paid(reference);
    }

    public RefundResult Refund(string reference, decimal amount) =>
        amount <= 0 ? RefundResult.Failed("Err.RefundAmountInvalid")
                    : RefundResult.Done($"REF-{reference}", amount);
}

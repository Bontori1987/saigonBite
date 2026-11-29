// ---------------------------------------------------------------------------
// Version  : 1.1  (29 Nov 2026, M1 (Hua Thuc Nhi))
// Changed  : Removed the duplicate PaymentMethod and CustomerType enums. CodLimit now defaults to PricingPolicy.CashLimit (NFR2a).
// Previous : 1.0 (29 Nov 2026, M3)
// ---------------------------------------------------------------------------
using SaigonBite.Domain.Pricing;

namespace SaigonBite.Domain.Payments;

// MERGED: PaymentMethod and CustomerType used to be declared here as well. They now live once,
// in SaigonBite.Domain.Pricing (PricingContracts.cs), because PricingEngine reads them for BR13
// and BR14 and two parallel copies could not be assigned to each other. The names there follow
// the specification: VNPay (the brand's own spelling), CashOnDelivery, ForeignTourist.

/// <summary>Where one payment attempt ended up â€” FR35.</summary>
public enum PaymentStatus { Pending, Paid, Declined, Refunded }

/// <summary>
/// Whether a row took money or gave it back. A refund is a NEW row rather than an edit to the
/// original, so the charge history survives â€” NFR7, and report R1 needs both figures (FR49).
/// </summary>
public enum PaymentKind { Charge, Refund }

/// <summary>Everything a strategy needs. Amount is the ROUNDED order total in VND (BR11).</summary>
public sealed record PaymentRequest(int OrderId, decimal Amount, CustomerType CustomerType);

public sealed record PaymentResult(bool Success, PaymentStatus Status, string? Reference = null, string? ErrorKey = null)
{
    public static PaymentResult Paid(string reference) => new(true, PaymentStatus.Paid, reference);
    public static PaymentResult Pending() => new(true, PaymentStatus.Pending);                 // COD: cash comes later (FR44)
    public static PaymentResult Declined(string errorKey) => new(false, PaymentStatus.Declined, null, errorKey);
}

public sealed record RefundResult(bool Success, decimal Amount, string? Reference = null, string? ErrorKey = null)
{
    public static RefundResult Done(string reference, decimal amount) => new(true, amount, reference);
    public static RefundResult NothingToRefund() => new(true, 0m);
    public static RefundResult Failed(string errorKey) => new(false, 0m, null, errorKey);
}

public class PaymentOptions
{
    /// <summary>
    /// BR14: COD is allowed when the rounded total is at most this value, inclusive.
    ///
    /// MERGED: the default now comes from PricingPolicy.CashLimit rather than a second literal
    /// 1_000_000. NFR2a requires every rule threshold to be declared once, and PricingEngine
    /// already rejects an over-limit COD order before one is ever created â€” this is the second
    /// line of defence at charge time, not a second definition of the number.
    /// </summary>
    public decimal CodLimit { get; set; } = PricingPolicy.CashLimit;
}

public class MockGatewayOptions
{
    /// <summary>The "approve / decline switch" of the mock gateway (A-03). false = every online payment is declined.</summary>
    public bool ApproveAll { get; set; } = true;
}

public class InvalidPaymentMethodException(PaymentMethod method, CustomerType customerType)
    : Exception($"Payment method {method} is not allowed for {customerType}.");

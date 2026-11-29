namespace SaigonBite.Domain.Payments;

// If Nhi's Eligibility code already defines PaymentMethod or CustomerType in the Domain project, DELETE the
// matching enum below and keep hers (the names here follow the report: A-04, BR13, BR14).
public enum PaymentMethod { MoMo = 1, VnPay = 2, ApplePay = 3, PayPal = 4, Cod = 5 }
public enum CustomerType { Local = 1, Tourist = 2 }
public enum PaymentStatus { Pending = 1, Paid = 2, Declined = 3, Refunded = 4 }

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
    /// <summary>BR14: COD allowed when the rounded total is at most this value (inclusive).</summary>
    public decimal CodLimit { get; set; } = 1_000_000m;
}

public class MockGatewayOptions
{
    /// <summary>The "approve / decline switch" of the mock gateway (A-04). false = every online payment is declined.</summary>
    public bool ApproveAll { get; set; } = true;
}

public class InvalidPaymentMethodException(PaymentMethod method, CustomerType customerType)
    : Exception($"Payment method {method} is not allowed for {customerType}.");

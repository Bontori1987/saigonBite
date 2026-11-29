// ---------------------------------------------------------------------------
// Version  : 1.1  (29 Nov 2026, M1 (Hua Thuc Nhi))
// Changed  : PaymentStatus and PaymentKind moved to SaigonBite.Domain.Payments so there is one copy of each.
// Previous : 1.0 (28 Nov 2026, M1)
// ---------------------------------------------------------------------------
using System;
using SaigonBite.Domain.Payments;
using SaigonBite.Domain.Pricing;

namespace SaigonBite.Domain.Orders;

/// <summary>
/// One payment record per attempt â€” FR35, FR39, FR45.
///
/// A COD order is created with <see cref="PaymentStatus.Pending"/> and only becomes Paid when
/// the shipper confirms the cash (BR14, FR44). An online order is created only after the mock
/// gateway approves, so its first record is already Paid.
///
/// A cancellation or a failed delivery adds a SECOND row of kind <see cref="PaymentKind.Refund"/>
/// rather than editing the first. Overwriting would erase what was originally charged, which
/// report R1 (FR49) and the audit trail (NFR7) both need.
///
/// MERGED: PaymentStatus and PaymentKind now live in SaigonBite.Domain.Payments, next to the
/// strategies that produce them, so there is one copy of each.
/// </summary>
public sealed class Payment
{
    public int Id { get; set; }

    public int OrderId { get; set; }
    public Order? Order { get; set; }

    public PaymentMethod Method { get; set; }
    public PaymentKind Kind { get; set; }

    /// <summary>Always positive. The kind says whether it moves money in or out.</summary>
    public decimal Amount { get; set; }

    public PaymentStatus Status { get; set; }

    /// <summary>Reference returned by the simulated gateway â€” FR35.</summary>
    public string? GatewayRef { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

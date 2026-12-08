// ---------------------------------------------------------------------------
// Version  : 1.0  (29 Nov 2026, M1 (Hua Thuc Nhi))
// Created  : The single conversion point between the domain enums
//            (SaigonBite.Domain) and the persistence enums
//            (SaigonBite.Data.Entities, M2).
// ---------------------------------------------------------------------------

using DataEntities = SaigonBite.Data.Entities;
using SaigonBite.Domain.Payments;
using SaigonBite.Domain.Pricing;

namespace SaigonBite.Business.Payments;

/// <summary>
/// The domain and the database each keep their own copy of these enums, on purpose.
///
/// The rules in SaigonBite.Domain must not change because a column changed, and the ORDERS
/// and PAYMENT columns must not change because a rule changed. That is the 3-tier separation
/// the project promises in section 2.5, and it is only honest if the two sides are genuinely
/// allowed to differ. They already do: the domain spells the cash method CashOnDelivery and
/// the schema spells it COD; the domain says ForeignTourist and the schema says Tourist.
///
/// This class is the one place those two vocabularies meet. Nothing else in the solution
/// converts between them, so a new payment method is still "one new class plus one
/// registration line" (NFR2b) plus one line in each direction here.
/// </summary>
internal static class PaymentMapping
{
    public static DataEntities.PaymentMethod ToData(this PaymentMethod method) => method switch
    {
        PaymentMethod.MoMo           => DataEntities.PaymentMethod.MoMo,
        PaymentMethod.VNPay          => DataEntities.PaymentMethod.VNPay,
        PaymentMethod.ApplePay       => DataEntities.PaymentMethod.ApplePay,
        PaymentMethod.PayPal         => DataEntities.PaymentMethod.PayPal,
        PaymentMethod.CashOnDelivery => DataEntities.PaymentMethod.COD,
        PaymentMethod.ZaloPay        => DataEntities.PaymentMethod.ZaloPay,
        _ => throw new ArgumentOutOfRangeException(nameof(method), method, "Unmapped payment method.")
    };

    public static PaymentMethod ToDomain(this DataEntities.PaymentMethod method) => method switch
    {
        DataEntities.PaymentMethod.MoMo     => PaymentMethod.MoMo,
        DataEntities.PaymentMethod.VNPay    => PaymentMethod.VNPay,
        DataEntities.PaymentMethod.ApplePay => PaymentMethod.ApplePay,
        DataEntities.PaymentMethod.PayPal   => PaymentMethod.PayPal,
        DataEntities.PaymentMethod.COD      => PaymentMethod.CashOnDelivery,
        DataEntities.PaymentMethod.ZaloPay  => PaymentMethod.ZaloPay,
        _ => throw new ArgumentOutOfRangeException(nameof(method), method, "Unmapped payment method.")
    };

    public static CustomerType ToDomain(this DataEntities.CustomerType type) =>
        type == DataEntities.CustomerType.Tourist ? CustomerType.ForeignTourist : CustomerType.Local;

    public static DataEntities.CustomerType ToData(this CustomerType type) =>
        type == CustomerType.ForeignTourist ? DataEntities.CustomerType.Tourist : DataEntities.CustomerType.Local;

    public static DataEntities.PaymentKind ToData(this PaymentKind kind) => kind switch
    {
        PaymentKind.Charge => DataEntities.PaymentKind.Charge,
        PaymentKind.Refund => DataEntities.PaymentKind.Refund,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unmapped payment kind.")
    };

    public static DataEntities.PaymentStatus ToData(this PaymentStatus status) => status switch
    {
        PaymentStatus.Pending  => DataEntities.PaymentStatus.Pending,
        PaymentStatus.Paid     => DataEntities.PaymentStatus.Paid,
        PaymentStatus.Declined => DataEntities.PaymentStatus.Declined,
        PaymentStatus.Refunded => DataEntities.PaymentStatus.Refunded,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unmapped payment status.")
    };

    public static PaymentStatus ToDomain(this DataEntities.PaymentStatus status) => status switch
    {
        DataEntities.PaymentStatus.Pending  => PaymentStatus.Pending,
        DataEntities.PaymentStatus.Paid     => PaymentStatus.Paid,
        DataEntities.PaymentStatus.Declined => PaymentStatus.Declined,
        DataEntities.PaymentStatus.Refunded => PaymentStatus.Refunded,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unmapped payment status.")
    };
}

// ---------------------------------------------------------------------------
// Version  : 1.0  (30 Nov 2026, M1 (Hua Thuc Nhi))
// Created  : The single conversion point between the voucher enum in
//            SaigonBite.Domain.Pricing and the one in SaigonBite.Data.Entities,
//            following the pattern PaymentMapping already sets for payments.
// ---------------------------------------------------------------------------

using DataEntities = SaigonBite.Data.Entities;
using DomainPricing = SaigonBite.Domain.Pricing;

namespace SaigonBite.Business.Vouchers;

/// <summary>
/// VoucherType exists twice on purpose, once for the rules and once for the VOUCHER column, exactly
/// as PaymentMethod and CustomerType do. The two happen to spell their members the same today, which
/// is precisely why the conversion must be written down somewhere: an implicit cast would compile and
/// keep compiling right up until one side renames a member.
///
/// This is the only place in the solution that converts between them.
/// </summary>
internal static class VoucherMapping
{
    public static DomainPricing.VoucherType ToDomain(this DataEntities.VoucherType type) => type switch
    {
        DataEntities.VoucherType.Percent => DomainPricing.VoucherType.Percent,
        DataEntities.VoucherType.Fixed   => DomainPricing.VoucherType.Fixed,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unmapped voucher type.")
    };

    public static DataEntities.VoucherType ToData(this DomainPricing.VoucherType type) => type switch
    {
        DomainPricing.VoucherType.Percent => DataEntities.VoucherType.Percent,
        DomainPricing.VoucherType.Fixed   => DataEntities.VoucherType.Fixed,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unmapped voucher type.")
    };
}

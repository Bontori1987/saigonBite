// ---------------------------------------------------------------------------
// Version  : 1.0  (30 Nov 2026, M1 (Hua Thuc Nhi))
// Created  : Input and output shapes for UC4 Voucher (FR19). Controllers and
//            views see only these, never an EF entity.
// ---------------------------------------------------------------------------

using DataEntities = SaigonBite.Data.Entities;

namespace SaigonBite.Business.Vouchers;

/// <summary>
/// What the Admin typed on the create or edit form (FR19).
///
/// The three money fields are kept as typed, the way HubInput keeps kitchen capacity as a string, so
/// that "abc", "-5" and an empty box all come back with the same clear message instead of silently
/// becoming 0 during model binding.
/// </summary>
public sealed class VoucherInput
{
    public string? Code { get; set; }
    public DataEntities.VoucherType Type { get; set; } = DataEntities.VoucherType.Percent;

    /// <summary>A percentage from 1 to 100 for PERCENT, or a VND amount above 0 for FIXED.</summary>
    public string? Value { get; set; }

    /// <summary>Required for PERCENT, ignored for FIXED — BR9 clamps a fixed amount to (S - Q) anyway.</summary>
    public string? MaxDiscount { get; set; }

    public string? MinSubtotal { get; set; }
    public DateOnly? ValidFrom { get; set; }
    public DateOnly? ValidTo { get; set; }

    /// <summary>BR9: switched off, but not deleted. The two are separate columns for a reason.</summary>
    public bool IsActive { get; set; } = true;
}

/// <summary>Which half of the Admin list to show (FR19), mirroring HubListFilter.</summary>
public enum VoucherListFilter { Live, Deleted }

/// <summary>
/// What a voucher is doing right now, worked out from the delete flag, the active flag and today's
/// date. One badge the Admin can read at a glance instead of three columns to cross-reference.
/// </summary>
public enum VoucherState
{
    Usable,     // active and inside its window
    Paused,     // IsActive = false, still exists
    Scheduled,  // window has not opened yet
    Expired,    // window has closed
    Deleted     // IsDeleted = true
}

public sealed record VoucherListItem(
    int Id, string Code, DataEntities.VoucherType Type, decimal Value, decimal? MaxDiscount,
    decimal MinSubtotal, DateOnly ValidFrom, DateOnly ValidTo, bool IsActive, bool IsDeleted,
    VoucherState State, int TimesUsed);

public sealed record VoucherListPage(IReadOnlyList<VoucherListItem> Items, int LiveCount, int DeletedCount);

/// <summary>
/// One voucher for the detail and delete screens. <paramref name="TimesUsed"/> and
/// <paramref name="TotalDiscountGiven"/> read PRICE_SNAPSHOT, so they report what was actually
/// charged rather than what the voucher promises today (BR17).
/// </summary>
public sealed record VoucherDetail(
    int Id, string Code, DataEntities.VoucherType Type, decimal Value, decimal? MaxDiscount,
    decimal MinSubtotal, DateOnly ValidFrom, DateOnly ValidTo, bool IsActive, bool IsDeleted,
    DateTime? DeletedAt, VoucherState State, int TimesUsed, decimal TotalDiscountGiven);

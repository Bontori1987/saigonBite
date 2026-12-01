// ---------------------------------------------------------------------------
// Version  : 1.0  (30 Nov 2026, M1 (Hua Thuc Nhi))
// Created  : UC4 Voucher, Admin side (FR19): list, read, create, update and
//            soft delete. The rules that decide whether a voucher may exist
//            live in SaigonBite.Domain.Vouchers.VoucherValidator and are not
//            repeated here; this class supplies the database around them.
// ---------------------------------------------------------------------------

using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SaigonBite.Business.Auditing;
using SaigonBite.Business.Common;
using SaigonBite.Data;
using SaigonBite.Domain.Vouchers;
using DataEntities = SaigonBite.Data.Entities;

namespace SaigonBite.Business.Vouchers;

/// <summary>
/// UC4 Manage Vouchers (owner 523C0021): full CRUD with soft delete. FR19, BR9, NFR7.
///
/// There is deliberately no method here that works out V. BR9 is implemented once, in
/// PricingEngine step (3), and the checkout reads it from there through QuoteAsync. A second
/// implementation in this service would be a second copy of the rule, which is exactly what NFR2a
/// forbids. What this service does for FR20 is resolve a code to a voucher; the engine prices it.
/// </summary>
public interface IVoucherService
{
    Task<VoucherListPage> ListAsync(string? search, VoucherListFilter filter);
    Task<VoucherDetail?> GetDetailAsync(int id);
    Task<VoucherInput?> GetInputAsync(int id);
    Task<ServiceResult<int>> CreateAsync(VoucherInput input, Actor actor);
    Task<ServiceResult> UpdateAsync(int id, VoucherInput input, Actor actor);
    Task<ServiceResult> DeleteAsync(int id, Actor actor);
}

public sealed class VoucherService : IVoucherService
{
    /// <summary>The VOUCHER.Code column. A code longer than this is refused before the database sees it.</summary>
    public const int MaxCodeLength = 30;

    private readonly AppDbContext _db;
    private readonly IAuditService _audit;
    private readonly IClock _clock;

    public VoucherService(AppDbContext db, IAuditService audit, IClock clock)
    {
        _db = db;
        _audit = audit;
        _clock = clock;
    }

    // ------------------------------------------------------------------ Read (FR19)

    public async Task<VoucherListPage> ListAsync(string? search, VoucherListFilter filter)
    {
        // The Admin list has to show deleted vouchers on its second tab, so it opts out of the
        // soft-delete filter and decides for itself, the way HubService.ListAsync does.
        var all = _db.Vouchers.IgnoreQueryFilters().AsNoTracking();
        var liveCount = await all.CountAsync(v => !v.IsDeleted);
        var deletedCount = await all.CountAsync(v => v.IsDeleted);

        var q = all.Where(v => v.IsDeleted == (filter == VoucherListFilter.Deleted));
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            q = q.Where(v => v.Code.Contains(s));
        }

        var rows = await q.OrderBy(v => v.Code).ToListAsync();

        // One round trip for the usage counts rather than one per row (NFR1).
        var ids = rows.Select(v => v.Id).ToList();
        var used = await _db.Orders.AsNoTracking()
            .Where(o => o.VoucherId != null && ids.Contains(o.VoucherId.Value))
            .GroupBy(o => o.VoucherId!.Value)
            .Select(g => new { VoucherId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.VoucherId, x => x.Count);

        var items = rows.Select(v => new VoucherListItem(
            v.Id, v.Code, v.Type, v.Value, v.MaxDiscount, v.MinSubtotal, v.ValidFrom, v.ValidTo,
            v.IsActive, v.IsDeleted, StateOf(v), used.GetValueOrDefault(v.Id))).ToList();

        return new VoucherListPage(items, liveCount, deletedCount);
    }

    public async Task<VoucherDetail?> GetDetailAsync(int id)
    {
        var v = await _db.Vouchers.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (v is null) return null;

        var timesUsed = await _db.Orders.CountAsync(o => o.VoucherId == id);

        // Read from the snapshot, not from this voucher's current Value: BR17 means an order keeps
        // the discount it was charged even after the voucher is edited.
        var given = await _db.Orders.AsNoTracking()
            .Where(o => o.VoucherId == id && o.Snapshot != null)
            .SumAsync(o => (decimal?)o.Snapshot!.VoucherDiscount) ?? 0m;

        return new VoucherDetail(v.Id, v.Code, v.Type, v.Value, v.MaxDiscount, v.MinSubtotal,
            v.ValidFrom, v.ValidTo, v.IsActive, v.IsDeleted, v.DeletedAt, StateOf(v), timesUsed, given);
    }

    public async Task<VoucherInput?> GetInputAsync(int id)
    {
        // A deleted voucher is not editable, so this one keeps the filter on.
        var v = await _db.Vouchers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (v is null) return null;

        return new VoucherInput
        {
            Code = v.Code,
            Type = v.Type,
            Value = Money(v.Value),
            MaxDiscount = v.MaxDiscount is null ? null : Money(v.MaxDiscount.Value),
            MinSubtotal = Money(v.MinSubtotal),
            ValidFrom = v.ValidFrom,
            ValidTo = v.ValidTo,
            IsActive = v.IsActive
        };
    }

    // ------------------------------------------------------------------ Create (FR19)

    public async Task<ServiceResult<int>> CreateAsync(VoucherInput input, Actor actor)
    {
        var (result, draft) = await ValidateAsync(input, excludeId: null);
        if (!result.Succeeded) return ServiceResult<int>.From(result);

        var voucher = new DataEntities.Voucher
        {
            Code = draft!.Code,
            Type = draft.Type.ToData(),
            Value = draft.Value,
            MaxDiscount = draft.MaxDiscount,
            MinSubtotal = draft.MinSubtotal,
            ValidFrom = draft.ValidFrom,
            ValidTo = draft.ValidTo,
            IsActive = input.IsActive
        };

        // The id only exists after the insert, so the voucher and its audit row are saved in one
        // transaction: if either fails, neither is kept (NFR7), as HubService.CreateAsync does.
        await using var tx = await _db.Database.BeginTransactionAsync();
        _db.Vouchers.Add(voucher);
        await _db.SaveChangesAsync();
        _audit.Record(actor, nameof(DataEntities.Voucher), voucher.Id.ToString(), "Create", null, Describe(voucher));
        await _db.SaveChangesAsync();
        await tx.CommitAsync();

        return ServiceResult<int>.Ok(voucher.Id);
    }

    // ------------------------------------------------------------------ Update (FR19)

    public async Task<ServiceResult> UpdateAsync(int id, VoucherInput input, Actor actor)
    {
        var voucher = await _db.Vouchers.FirstOrDefaultAsync(v => v.Id == id);
        if (voucher is null) return ServiceResult.Fail("", "This voucher does not exist or has been deleted.");

        var (result, draft) = await ValidateAsync(input, excludeId: id);
        if (!result.Succeeded) return result;

        var before = Describe(voucher);

        voucher.Code = draft!.Code;
        voucher.Type = draft.Type.ToData();
        voucher.Value = draft.Value;
        voucher.MaxDiscount = draft.MaxDiscount;
        voucher.MinSubtotal = draft.MinSubtotal;
        voucher.ValidFrom = draft.ValidFrom;
        voucher.ValidTo = draft.ValidTo;
        voucher.IsActive = input.IsActive;

        _audit.Record(actor, nameof(DataEntities.Voucher), voucher.Id.ToString(), "Update", before, Describe(voucher));
        await _db.SaveChangesAsync();
        return ServiceResult.Ok();
    }

    // ------------------------------------------------------------------ Delete = soft delete (FR19)

    /// <summary>
    /// Unlike a hub, a voucher is never refused a delete. A hub with unfinished orders still has work
    /// to do; a voucher that orders already used has nothing left to do, and those orders keep their
    /// stored discount because PRICE_SNAPSHOT holds the terms (BR17) and the row itself is kept.
    /// </summary>
    public async Task<ServiceResult> DeleteAsync(int id, Actor actor)
    {
        var voucher = await _db.Vouchers.FirstOrDefaultAsync(v => v.Id == id);
        if (voucher is null) return ServiceResult.Fail("", "This voucher does not exist or has already been deleted.");

        voucher.IsDeleted = true;
        voucher.DeletedAt = _clock.Now;

        _audit.Record(actor, nameof(DataEntities.Voucher), voucher.Id.ToString(), "Delete",
                      new { IsDeleted = false }, new { IsDeleted = true, voucher.DeletedAt });
        await _db.SaveChangesAsync();
        return ServiceResult.Ok();
    }

    // ------------------------------------------------------------------ Validation (FR19)

    /// <summary>
    /// Turns the form into a <see cref="VoucherDraft"/> and hands it to the domain validator.
    ///
    /// Only the mechanical checks live here — a box left empty, something that is not a number, a code
    /// longer than the column. Every rule that is part of FR19 (unique code, 1 to 100 for a percentage,
    /// a cap on a percentage, a positive fixed amount, a window that does not run backwards) belongs to
    /// VoucherValidator, which has no database and is unit-tested on its own as T-54 to T-62.
    /// </summary>
    private async Task<(ServiceResult Result, VoucherDraft? Draft)> ValidateAsync(VoucherInput input, int? excludeId)
    {
        var r = new ServiceResult();

        var code = (input.Code ?? "").Trim().ToUpperInvariant();
        if (code.Length == 0)
            r.AddError(nameof(VoucherInput.Code), "Enter the voucher code.");
        else if (code.Length > MaxCodeLength)
            r.AddError(nameof(VoucherInput.Code), "A voucher code can have at most {0} characters.", MaxCodeLength);
        else if (code.Any(char.IsWhiteSpace))
            r.AddError(nameof(VoucherInput.Code), "A voucher code cannot contain spaces: the customer has to type it.");

        if (!TryMoney(input.Value, out var value))
            r.AddError(nameof(VoucherInput.Value), input.Type == DataEntities.VoucherType.Percent
                ? "Enter the percentage as a number, for example 10."
                : "Enter the discount amount as a number, for example 50000.");

        // MaxDiscount is only meaningful for a percentage. BR9 clamps a fixed amount to (S - Q), so a
        // cap on it would be dead configuration, and the form hides the field in that case.
        decimal? maxDiscount = null;
        if (input.Type == DataEntities.VoucherType.Percent)
        {
            if (!TryMoney(input.MaxDiscount, out var cap))
                r.AddError(nameof(VoucherInput.MaxDiscount), "Enter the maximum discount in VND, for example 30000.");
            else
                maxDiscount = cap;
        }

        if (!TryMoney(input.MinSubtotal, out var minSubtotal))
            r.AddError(nameof(VoucherInput.MinSubtotal), "Enter the minimum order value in VND, or 0 for no minimum.");
        else if (minSubtotal < 0)
            r.AddError(nameof(VoucherInput.MinSubtotal), "The minimum order value cannot be negative.");

        if (input.ValidFrom is null) r.AddError(nameof(VoucherInput.ValidFrom), "Choose the first day the voucher is valid.");
        if (input.ValidTo is null) r.AddError(nameof(VoucherInput.ValidTo), "Choose the last day the voucher is valid.");

        if (!r.Succeeded) return (r, null);

        var draft = new VoucherDraft(code, input.Type.ToDomain(), value, maxDiscount, minSubtotal,
                                     input.ValidFrom!.Value, input.ValidTo!.Value);

        // Codes already taken. Deleted vouchers are left out on purpose: the unique index is filtered
        // on IsDeleted, so a code is free again once it is deleted. When editing, the voucher must not
        // collide with itself.
        var existingCodes = await _db.Vouchers
            .Where(v => excludeId == null || v.Id != excludeId)
            .Select(v => v.Code)
            .ToListAsync();

        var rejection = VoucherValidator.Validate(draft, existingCodes);
        if (rejection != VoucherRejection.None)
        {
            r.AddError(FieldFor(rejection), VoucherValidator.DescribeRejection(rejection));
            return (r, null);
        }

        return (r, draft);
    }

    private static string FieldFor(VoucherRejection rejection) => rejection switch
    {
        VoucherRejection.DuplicateCode         => nameof(VoucherInput.Code),
        VoucherRejection.PercentOutOfRange     => nameof(VoucherInput.Value),
        VoucherRejection.PercentWithoutCap     => nameof(VoucherInput.MaxDiscount),
        VoucherRejection.FixedValueNotPositive => nameof(VoucherInput.Value),
        VoucherRejection.InvalidDateRange      => nameof(VoucherInput.ValidTo),
        _                                      => ""
    };

    // ------------------------------------------------------------------ Small helpers

    /// <summary>
    /// Accepts "30000" and "30,000" and "30 000" alike. Thousands separators are stripped rather than
    /// parsed by culture, because both UI languages format VND the same way (see Program.cs) and a
    /// comma in this box always means a grouping, never a decimal point.
    /// </summary>
    private static bool TryMoney(string? text, out decimal value)
    {
        value = 0m;
        var t = (text ?? "").Replace(",", "").Replace(" ", "").Replace(" ", "").Trim();
        return t.Length > 0
            && decimal.TryParse(t, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
                                CultureInfo.InvariantCulture, out value);
    }

    private static string Money(decimal d) =>
        d == decimal.Truncate(d)
            ? decimal.Truncate(d).ToString(CultureInfo.InvariantCulture)
            : d.ToString(CultureInfo.InvariantCulture);

    private VoucherState StateOf(DataEntities.Voucher v)
    {
        if (v.IsDeleted) return VoucherState.Deleted;
        if (!v.IsActive) return VoucherState.Paused;

        var today = _clock.Today;                       // A-14: Vietnam time
        if (today < v.ValidFrom) return VoucherState.Scheduled;
        if (today > v.ValidTo) return VoucherState.Expired;
        return VoucherState.Usable;
    }

    private static object Describe(DataEntities.Voucher v) =>
        new { v.Code, Type = v.Type.ToString(), v.Value, v.MaxDiscount, v.MinSubtotal, v.ValidFrom, v.ValidTo, v.IsActive };
}

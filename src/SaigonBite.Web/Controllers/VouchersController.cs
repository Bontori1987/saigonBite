// ---------------------------------------------------------------------------
// Version  : 1.0  (30 Nov 2026, M1 (Hua Thuc Nhi))
// Created  : UC4 Manage Vouchers, Admin side (FR19). Presentation only: it
//            checks the role and the form, calls IVoucherService and picks a
//            view. No business rule and no database access here (NFR2), the
//            same contract HubsController follows for UC2.
// ---------------------------------------------------------------------------

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using SaigonBite.Business.Auditing;
using SaigonBite.Business.Vouchers;
using SaigonBite.Web.Infrastructure;

namespace SaigonBite.Web.Controllers;

public sealed record VoucherListViewModel(VoucherListPage Page, string? Search, VoucherListFilter Filter);

public sealed class VoucherFormViewModel
{
    public int? Id { get; set; }
    public VoucherInput Input { get; set; } = new();
}

public sealed record VoucherDetailViewModel(VoucherDetail Voucher, IReadOnlyList<AuditEntry> History);

/// <summary>UC4 Manage Vouchers (523C0021). Admin only; every other role gets HTTP 403 (NFR4).</summary>
[Authorize(Roles = Roles.Admin)]
[Route("admin/vouchers")]
public sealed class VouchersController : Controller
{
    private readonly IVoucherService _vouchers;
    private readonly IAuditService _audit;
    private readonly IStringLocalizer<SharedResource> _l;

    public VouchersController(IVoucherService vouchers, IAuditService audit, IStringLocalizer<SharedResource> l)
    {
        _vouchers = vouchers;
        _audit = audit;
        _l = l;
    }

    // ---------------- Read (FR19)

    [HttpGet("")]
    public async Task<IActionResult> Index(string? search, string? show)
    {
        var filter = show == "deleted" ? VoucherListFilter.Deleted : VoucherListFilter.Live;
        return View(new VoucherListViewModel(await _vouchers.ListAsync(search, filter), search, filter));
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id)
    {
        var voucher = await _vouchers.GetDetailAsync(id);
        if (voucher is null) return NotFound();
        return View(new VoucherDetailViewModel(voucher, await _audit.ListAsync("Voucher", id.ToString(), 20)));
    }

    // ---------------- Create (FR19)

    [HttpGet("create")]
    public IActionResult Create()
    {
        // A sensible window rather than two empty boxes: today to a month out, which is what most
        // promotions are, and the admin can still change both.
        var today = DateOnly.FromDateTime(DateTime.Now);
        return View("Form", new VoucherFormViewModel
        {
            Input = new VoucherInput { ValidFrom = today, ValidTo = today.AddMonths(1) }
        });
    }

    [HttpPost("create")]
    public async Task<IActionResult> Create([Bind(Prefix = "Input")] VoucherInput input)
    {
        var result = await _vouchers.CreateAsync(input, User.ToActor());
        if (!result.Succeeded)
        {
            ModelState.AddServiceErrors(result, _l, "Input.");
            return View("Form", new VoucherFormViewModel { Input = input });
        }
        TempData["Flash"] = _l["Voucher “{0}” was created.", (input.Code ?? "").Trim().ToUpperInvariant()].Value;
        return RedirectToAction(nameof(Details), new { id = result.Value });
    }

    // ---------------- Update (FR19)

    [HttpGet("{id:int}/edit")]
    public async Task<IActionResult> Edit(int id)
    {
        var input = await _vouchers.GetInputAsync(id);
        return input is null ? NotFound() : View("Form", new VoucherFormViewModel { Id = id, Input = input });
    }

    [HttpPost("{id:int}/edit")]
    public async Task<IActionResult> Edit(int id, [Bind(Prefix = "Input")] VoucherInput input)
    {
        var result = await _vouchers.UpdateAsync(id, input, User.ToActor());
        if (!result.Succeeded)
        {
            ModelState.AddServiceErrors(result, _l, "Input.");
            return View("Form", new VoucherFormViewModel { Id = id, Input = input });
        }
        TempData["Flash"] = _l["The voucher was saved. Orders already placed keep the discount they were charged."].Value;
        return RedirectToAction(nameof(Details), new { id });
    }

    // ---------------- Delete = soft delete (FR19)

    [HttpGet("{id:int}/delete")]
    public async Task<IActionResult> Delete(int id)
    {
        var voucher = await _vouchers.GetDetailAsync(id);
        return voucher is null ? NotFound() : View(voucher);
    }

    [HttpPost("{id:int}/delete"), ActionName("Delete")]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        var result = await _vouchers.DeleteAsync(id, User.ToActor());
        if (!result.Succeeded)
        {
            TempData["Error"] = _l.Localize(result.Errors[0]);
            return RedirectToAction(nameof(Delete), new { id });
        }
        TempData["Flash"] = _l["The voucher was deleted. Customers can no longer apply it; orders that used it are unchanged."].Value;
        return RedirectToAction(nameof(Index), new { show = "deleted" });
    }
}

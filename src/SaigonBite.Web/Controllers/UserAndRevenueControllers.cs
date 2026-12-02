using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using SaigonBite.Business.Accounts;
using SaigonBite.Business.Common;
using SaigonBite.Business.Reports;
using SaigonBite.Data.Entities;
using SaigonBite.Web.Infrastructure;
using SaigonBite.Web.ViewModels;

namespace SaigonBite.Web.Controllers;

/// <summary>UC5 account management by the Admin (523K0043): list, create staff, deactivate and reactivate (FR6).</summary>
[Authorize(Roles = Roles.Admin)]
[Route("admin/users")]
public sealed class UsersController : Controller
{
    private readonly IRegistrationService _accounts;
    private readonly IStringLocalizer<SharedResource> _l;

    public UsersController(IRegistrationService accounts, IStringLocalizer<SharedResource> l)
    {
        _accounts = accounts;
        _l = l;
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(string? q, int? page, int? pageSize)
    {
        var result = await _accounts.ListAsync(q, PageInfo.CleanPage(page), PageInfo.CleanSize(pageSize));
        return View(new UserListVm { Users = result.Items, Page = result.Info, Q = q });
    }

    [HttpGet("create")]
    public async Task<IActionResult> Create() => View(await Fill(new CreateStaffVm()));

    [HttpPost("create")]
    public async Task<IActionResult> Create(CreateStaffVm vm)
    {
        if (ModelState.IsValid && Enum.TryParse<UserRole>(vm.Role, out var role))
        {
            var r = await _accounts.CreateStaffAsync(vm.FullName, vm.Email, role, vm.HubId, vm.Password, User.ToActor());
            if (r.Succeeded) return RedirectToAction(nameof(Index));
            ModelState.AddServiceErrors(r, _l);
        }
        else
        {
            ModelState.LocalizeErrors(_l);
        }
        return View(await Fill(vm));
    }

    [HttpPost("set-active")]
    public async Task<IActionResult> SetActive(int id, bool active)
    {
        var r = await _accounts.SetActiveAsync(id, active, User.ToActor());
        if (!r.Succeeded) TempData["Error"] = _l.Localize(r.Errors[0]);
        return RedirectToAction(nameof(Index));
    }

    private async Task<CreateStaffVm> Fill(CreateStaffVm vm)
    {
        vm.Hubs = (await _accounts.HubOptionsAsync()).Select(h => new SelectListItem(h.Name, h.Id.ToString())).ToList();
        return vm;
    }
}

/// <summary>Report R1 Revenue (523K0043): a date range, revenue by brand and category and by payment method (FR17, FR33, FR35).</summary>
[Authorize(Roles = Roles.Admin)]
[Route("admin/reports")]
public sealed class RevenueController : Controller
{
    private readonly IRevenueReportService _reports;
    private readonly IClock _clock;
    private readonly IStringLocalizer<SharedResource> _l;

    public RevenueController(IRevenueReportService reports, IClock clock, IStringLocalizer<SharedResource> l)
    {
        _reports = reports;
        _clock = clock;
        _l = l;
    }

    [HttpGet("r1")]
    public async Task<IActionResult> Revenue(DateOnly? from, DateOnly? to)
    {
        var today = _clock.Today;
        var f = from ?? today.AddDays(-29);
        var t = to ?? today;
        if (f > t)
        {
            TempData["Error"] = _l["Err.DateRange"].Value;
            (f, t) = (t, f);
        }
        return View(new RevenueVm(f, t, await _reports.GetAsync(f, t)));
    }
}

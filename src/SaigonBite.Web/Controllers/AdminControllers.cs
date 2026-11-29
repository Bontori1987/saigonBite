using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using SaigonBite.Business.Auditing;
using SaigonBite.Business.Common;
using SaigonBite.Business.Reports;
using SaigonBite.Business.Settings;
using SaigonBite.Web.Infrastructure;

namespace SaigonBite.Web.Controllers;

/// <summary>City-wide heavy-rain flag (FR12, BR5). UC2, 523C0007.</summary>
[Authorize(Roles = Roles.Admin)]
[Route("admin/settings")]
public sealed class SettingsController : Controller
{
    private readonly ISystemSettingService _settings;
    private readonly IStringLocalizer<SharedResource> _l;

    public SettingsController(ISystemSettingService settings, IStringLocalizer<SharedResource> l)
    {
        _settings = settings;
        _l = l;
    }

    [HttpPost("heavy-rain")]
    public async Task<IActionResult> HeavyRain(bool on, string? returnUrl)
    {
        var result = await _settings.SetHeavyRainAsync(on, User.ToActor());
        if (result.Succeeded)
            TempData["Flash"] = on
                ? _l["Heavy rain is ON. Orders placed from now on get the 10,000 VND rain surcharge."].Value
                : _l["Heavy rain is OFF. Orders placed from now on get no rain surcharge."].Value;
        else
            TempData["Error"] = _l.Localize(result.Errors[0]);
        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl!) : RedirectToAction("Index", "Hubs");
    }
}

public sealed record HubUtilizationViewModel(DateOnly From, DateOnly To, int? HubId, IReadOnlyList<HubOption> HubOptions,
                                             HubUtilizationReport? Report, string? Error);

/// <summary>Report R2 Hub Utilization (FR50, FR51). 523C0007. Admin only; Kitchen Staff get 403.</summary>
[Authorize(Roles = Roles.Admin)]
[Route("admin/reports")]
public sealed class ReportsController : Controller
{
    private readonly IHubUtilizationReportService _r2;
    private readonly IClock _clock;
    private readonly IStringLocalizer<SharedResource> _l;

    public ReportsController(IHubUtilizationReportService r2, IClock clock, IStringLocalizer<SharedResource> l)
    {
        _r2 = r2;
        _clock = clock;
        _l = l;
    }

    [HttpGet("r2")]
    public async Task<IActionResult> HubUtilization(DateOnly? from, DateOnly? to, int? hubId)
    {
        // A-13: the default period is today.
        var f = from ?? _clock.Today;
        var t = to ?? f;
        var result = await _r2.BuildAsync(f, t, hubId);
        var error = result.Succeeded ? null : _l.Localize(result.Errors[0]);
        return View(new HubUtilizationViewModel(f, t, hubId, await _r2.GetHubOptionsAsync(), result.Value, error));
    }

    /// <summary>CSV built from the same report object as the screen, so the totals match (FR51).</summary>
    [HttpGet("r2.csv")]
    public async Task<IActionResult> HubUtilizationCsv(DateOnly? from, DateOnly? to, int? hubId)
    {
        var f = from ?? _clock.Today;
        var t = to ?? f;
        var result = await _r2.BuildAsync(f, t, hubId);
        if (!result.Succeeded) return BadRequest(_l.Localize(result.Errors[0]));

        var csv = Business.Reports.HubUtilizationCsv.Write(result.Value!);
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv)).ToArray(); // BOM so Excel reads UTF-8
        return File(bytes, "text/csv; charset=utf-8", $"R2_HubUtilization_{f:yyyyMMdd}_{t:yyyyMMdd}.csv");
    }
}

/// <summary>Read-only view of the append-only audit log (NFR7). There is no edit or delete action.</summary>
[Authorize(Roles = Roles.Admin)]
[Route("admin/audit")]
public sealed class AuditController : Controller
{
    private readonly IAuditService _audit;

    public AuditController(IAuditService audit) => _audit = audit;

    [HttpGet("")]
    public async Task<IActionResult> Index(string? entity) => View((entity, await _audit.ListAsync(entity, null, 200)));
}

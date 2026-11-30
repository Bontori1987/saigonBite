using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using SaigonBite.Domain.Reports;
using SaigonBite.Web.Services.Reports;

namespace SaigonBite.Web.Controllers.Admin;

public sealed record RevenueVm(DateOnly From, DateOnly To, RevenueReport Report);

[Authorize(Roles = Roles.Admin)]
public class ReportsController(IRevenueReportService reports, IStringLocalizer<SharedResource> loc) : Controller
{
    // Report R1 Revenue: choose a date range, see revenue by brand + category and by payment method.
    public async Task<IActionResult> Revenue(DateOnly? from, DateOnly? to)
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var f = from ?? today.AddDays(-29);
        var t = to ?? today;
        if (f > t) { TempData["Error"] = loc["Err.DateRange"].Value; (f, t) = (t, f); }
        return View(new RevenueVm(f, t, await reports.GetAsync(f, t)));
    }
}

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using SaigonBite.Business.Hubs;
using SaigonBite.Business.Settings;
using SaigonBite.Web.Infrastructure;

namespace SaigonBite.Web.Controllers;

public sealed record DashboardViewModel(RainFlagState Rain, HubListPage? Hubs);

[Authorize]
public sealed class HomeController : Controller
{
    private readonly ISystemSettingService _settings;
    private readonly IHubService _hubs;

    public HomeController(ISystemSettingService settings, IHubService hubs)
    {
        _settings = settings;
        _hubs = hubs;
    }

    /// <summary>Role dashboard. The Admin sees the rain flag and every hub's live load (FR12, FR9).</summary>
    public async Task<IActionResult> Index()
    {
        var rain = await _settings.GetHeavyRainAsync();
        var hubs = User.IsInRole(Roles.Admin) ? await _hubs.ListAsync(null, HubListFilter.Active) : null;
        return View(new DashboardViewModel(rain, hubs));
    }

    /// <summary>EN / VI switch (NFR3). Stored in a cookie; the page the user was on is shown again.</summary>
    [HttpPost("language"), AllowAnonymous]
    public IActionResult Language(string culture, string? returnUrl)
    {
        if (culture is not ("en-US" or "vi-VN")) culture = "en-US";
        Response.Cookies.Append(CookieRequestCultureProvider.DefaultCookieName,
            CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(culture)),
            new CookieOptions { Expires = DateTimeOffset.UtcNow.AddYears(1), IsEssential = true });
        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl!) : RedirectToAction(nameof(Index));
    }

    [Route("status/{code:int}"), AllowAnonymous, IgnoreAntiforgeryToken]
    public IActionResult Status(int code) => View(code);

    [Route("error"), AllowAnonymous, IgnoreAntiforgeryToken]
    public IActionResult Error() => View("Status", 500);
}

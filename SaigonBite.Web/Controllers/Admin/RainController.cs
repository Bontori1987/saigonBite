using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using SaigonBite.Web.Services.Settings;

namespace SaigonBite.Web.Controllers.Admin;

[Authorize(Roles = Roles.Admin)]
public class RainController(IHeavyRainService rain, UserManager<AppUser> users) : Controller
{
    public async Task<IActionResult> Index() => View(await rain.GetAsync());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Set(bool on)                       // FR12: switch on / off, record who and when
    {
        await rain.SetAsync(on, users.GetUserId(User)!);
        return RedirectToAction(nameof(Index));
    }
}

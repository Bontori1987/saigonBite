// ---------------------------------------------------------------------------
// Version  : 1.0  (30 Nov 2026, M1 (Hua Thuc Nhi))
// Created  : The demo role switcher. Signs the browser in as any demo account
//            in one click so a single presenter can walk through BR10 without
//            signing out between steps.
//
//            Development only, twice over: [DevelopmentOnly] answers 404
//            elsewhere, and IDemoAccountService is registered only in
//            Development, so outside it the controller could not be constructed
//            even if the filter were removed. Implements no FR; no use case may
//            depend on it.
// ---------------------------------------------------------------------------

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SaigonBite.Business.Accounts;
using SaigonBite.Web.Infrastructure;

namespace SaigonBite.Web.Controllers;

[DevelopmentOnly]
[Route("dev")]
public sealed class DevController : Controller
{
    private readonly IDemoAccountService _accounts;

    public DevController(IDemoAccountService accounts) => _accounts = accounts;

    /// <summary>
    /// AllowAnonymous so the presenter can drop straight into any role on a cold browser instead of
    /// signing in once by hand first. In Development the demo password is in
    /// appsettings.Development.json anyway, so this adds no access that was not already there.
    /// </summary>
    [HttpPost("switch"), AllowAnonymous]
    public async Task<IActionResult> Switch(int userId, string? returnUrl)
    {
        var user = await _accounts.AsAsync(userId);
        if (user is null) return NotFound();

        // Sign out first: switching from a customer to an admin must not leave the previous
        // identity's claims merged into the new principal.
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
            user.ToPrincipal(CookieAuthenticationDefaults.AuthenticationScheme));

        // The cart belongs to whoever filled it. Carrying a customer's cart into another account
        // would let the demo place an order for the wrong person (UC1 FR35).
        HttpContext.Session.Clear();

        // Only a local path, and never back to a page the new role cannot open: that would answer
        // 403 and make the switch look broken. Home decides what each role sees.
        return Url.IsLocalUrl(returnUrl) && !returnUrl!.StartsWith("/admin", StringComparison.OrdinalIgnoreCase)
            ? LocalRedirect(returnUrl)
            : RedirectToAction("Index", "Home");
    }
}

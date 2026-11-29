using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using SaigonBite.Business.Accounts;
using SaigonBite.Web.Infrastructure;

namespace SaigonBite.Web.Controllers;

public sealed class LoginViewModel
{
    [Required(ErrorMessage = "Enter your phone number or email.")]
    public string Identifier { get; set; } = "";

    [Required(ErrorMessage = "Enter your password."), DataType(DataType.Password)]
    public string Password { get; set; } = "";

    public string? ReturnUrl { get; set; }
}

/// <summary>Sign-in skeleton shared by all use cases. Registration and OTP are UC5 (523K0043).</summary>
[Route("account")]
public sealed class AccountController : Controller
{
    private readonly IAuthService _auth;
    private readonly IStringLocalizer<SharedResource> _l;

    public AccountController(IAuthService auth, IStringLocalizer<SharedResource> l)
    {
        _auth = auth;
        _l = l;
    }

    [HttpGet("login"), AllowAnonymous]
    public IActionResult Login(string? returnUrl) => View(new LoginViewModel { ReturnUrl = returnUrl });

    [HttpPost("login"), AllowAnonymous]
    public async Task<IActionResult> Login(LoginViewModel vm)
    {
        if (!ModelState.IsValid) return View(vm);

        var user = await _auth.SignInAsync(vm.Identifier, vm.Password);
        if (user is null)
        {
            // One generic message: it never says which part was wrong (NFR4).
            ModelState.AddModelError("", _l["The phone number, email or password is not correct."]);
            return View(vm);
        }

        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
            user.ToPrincipal(CookieAuthenticationDefaults.AuthenticationScheme));
        return Url.IsLocalUrl(vm.ReturnUrl) ? LocalRedirect(vm.ReturnUrl!) : RedirectToAction("Index", "Home");
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction(nameof(Login));
    }
}

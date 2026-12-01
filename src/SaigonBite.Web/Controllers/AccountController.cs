using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using SaigonBite.Business.Accounts;
using SaigonBite.Business.Common;
using SaigonBite.Web.Infrastructure;
using SaigonBite.Web.ViewModels;

namespace SaigonBite.Web.Controllers;

public sealed class LoginViewModel
{
    [Required(ErrorMessage = "Enter your phone number or email.")]
    public string Identifier { get; set; } = "";

    [Required(ErrorMessage = "Enter your password."), DataType(DataType.Password)]
    public string Password { get; set; } = "";

    public string? ReturnUrl { get; set; }
}

/// <summary>Sign-in (shared skeleton) plus registration and the simulated verification code (UC5, 523K0043).</summary>
[Route("account")]
public sealed class AccountController : Controller
{
    private readonly IAuthService _auth;
    private readonly IRegistrationService _registration;
    private readonly IStringLocalizer<SharedResource> _l;

    public AccountController(IAuthService auth, IRegistrationService registration, IStringLocalizer<SharedResource> l)
    {
        _auth = auth;
        _registration = registration;
        _l = l;
    }

    // ---------------- sign in and out
    [HttpGet("login"), AllowAnonymous]
    public IActionResult Login(string? returnUrl) => View(new LoginViewModel { ReturnUrl = returnUrl });

    [HttpPost("login"), AllowAnonymous]
    public async Task<IActionResult> Login(LoginViewModel vm)
    {
        if (!ModelState.IsValid) return View(vm);

        var user = await _auth.SignInAsync(vm.Identifier, vm.Password);
        if (user is null)
        {
            // Registered but not verified yet: a fresh code is issued and the customer is sent to the verification page (FR3).
            if (await _registration.ResendIfPendingAsync(vm.Identifier, vm.Password) is { } pending)
            {
                TempData["DemoCode"] = pending.Code;
                return RedirectToAction(nameof(Verify), new { userId = pending.UserId });
            }
            // One generic message: it never says which part was wrong (NFR4).
            ModelState.AddModelError("", _l["The phone number, email or password is not correct."]);
            return View(vm);
        }

        await SignInAsync(user);
        return Url.IsLocalUrl(vm.ReturnUrl) ? LocalRedirect(vm.ReturnUrl!) : RedirectToAction("Index", "Home");
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction(nameof(Login));
    }

    private Task SignInAsync(SignedInUser user) =>
        HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, user.ToPrincipal(CookieAuthenticationDefaults.AuthenticationScheme));

    // ---------------- registration (FR1, FR2, FR4)
    [HttpGet("register"), AllowAnonymous]
    public IActionResult Register(bool tourist = false) => View(new RegisterPageVm { IsTourist = tourist });

    [HttpPost("register/local"), AllowAnonymous]
    public async Task<IActionResult> RegisterLocal([Bind(Prefix = "Local")] RegisterLocalVm vm)
    {
        var page = new RegisterPageVm { Local = vm };
        if (!ModelState.IsValid) return Invalid(page);
        return await Created(await _registration.RegisterLocalAsync(vm.FullName, vm.Phone, vm.Password), page, "Local.");
    }

    [HttpPost("register/tourist"), AllowAnonymous]
    public async Task<IActionResult> RegisterTourist([Bind(Prefix = "Tourist")] RegisterTouristVm vm)
    {
        var page = new RegisterPageVm { IsTourist = true, Tourist = vm };
        if (!ModelState.IsValid) return Invalid(page);
        return await Created(await _registration.RegisterTouristAsync(vm.FullName, vm.PassportNumber, vm.Nationality, vm.Email, vm.Password), page, "Tourist.");
    }

    private IActionResult Invalid(RegisterPageVm page)
    {
        ModelState.LocalizeErrors(_l);
        return View("Register", page);
    }

    private Task<IActionResult> Created(ServiceResult<IssuedCode> r, RegisterPageVm page, string prefix)
    {
        if (!r.Succeeded)
        {
            ModelState.AddServiceErrors(r, _l, prefix);
            return Task.FromResult<IActionResult>(View("Register", page));
        }
        TempData["DemoCode"] = r.Value!.Code;               // SMS and email are simulated (A-03), so the code is shown on screen
        return Task.FromResult<IActionResult>(RedirectToAction(nameof(Verify), new { userId = r.Value.UserId }));
    }

    // ---------------- verification code (FR3): 6 digits, 5 minutes, 5 attempts
    [HttpGet("verify"), AllowAnonymous]
    public IActionResult Verify(int userId) => View(new VerifyVm { UserId = userId, DemoCode = TempData["DemoCode"] as string });

    [HttpPost("verify"), AllowAnonymous]
    public async Task<IActionResult> Verify(VerifyVm vm)
    {
        var r = await _registration.VerifyAsync(vm.UserId, vm.Code);
        if (!r.Succeeded)
        {
            ModelState.AddServiceErrors(r, _l);
            ModelState.Remove(nameof(VerifyVm.Code));
            // an expired code issues a new one in the service; show it again because the SMS is simulated
            string? demo = null;
            if (r.Errors[0].Message == "Err.CodeExpired")
                demo = (await _registration.ReissueAsync(vm.UserId))?.Code;      // a fresh code, shown on screen because the SMS is simulated
            return View(new VerifyVm { UserId = vm.UserId, DemoCode = demo });
        }
        await SignInAsync(r.Value!);
        return RedirectToAction("Index", "Home");
    }
}

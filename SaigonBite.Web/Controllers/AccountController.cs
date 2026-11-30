using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Localization;
using SaigonBite.Web.ViewModels;

namespace SaigonBite.Web.Controllers;

[AllowAnonymous]
public class AccountController(UserManager<AppUser> users, SignInManager<AppUser> signIn, IMemoryCache cache,
                               IStringLocalizer<SharedResource> loc) : Controller
{
    private sealed class PendingCode { public string Code = ""; public DateTime Expires; public int Attempts; }
    private static string Key(string userId) => "verify:" + userId;

    // ---------- Login (FR5) ----------
    [HttpGet] public IActionResult Login(string? returnUrl = null) => View(new LoginVm { ReturnUrl = returnUrl });

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginVm vm)
    {
        if (!ModelState.IsValid) return View(vm);
        var id = vm.Identifier.Trim();
        var user = await users.FindByNameAsync(id) ?? await users.FindByEmailAsync(id);   // phone for Local, email for everyone else

        // One generic message for every failure so the form never reveals which part was wrong (NFR4).
        if (user is null || !user.IsActive || !user.IsVerified)
        {
            if (user is { IsVerified: false, IsActive: true } && await users.CheckPasswordAsync(user, vm.Password))
                return RedirectToAction(nameof(Verify), new { userId = user.Id });
            ModelState.AddModelError("", loc["Err.LoginFailed"].Value);
            return View(vm);
        }
        var result = await signIn.PasswordSignInAsync(user, vm.Password, vm.RememberMe, lockoutOnFailure: true);
        if (!result.Succeeded) { ModelState.AddModelError("", loc["Err.LoginFailed"].Value); return View(vm); }

        if (!string.IsNullOrEmpty(vm.ReturnUrl) && Url.IsLocalUrl(vm.ReturnUrl)) return Redirect(vm.ReturnUrl);
        return await HomeFor(user);
    }

    private async Task<IActionResult> HomeFor(AppUser user)
    {
        var roles = await users.GetRolesAsync(user);
        if (roles.Contains(Roles.Admin)) return RedirectToAction("Index", "MenuItems");
        if (roles.Contains(Roles.KitchenStaff)) return RedirectToAction("Index", "Kitchen");
        if (roles.Contains(Roles.Shipper)) return RedirectToAction("Board", "Shipper");
        return Redirect("/");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout() { await signIn.SignOutAsync(); return Redirect("/"); }

    public IActionResult AccessDenied() => View();

    // ---------- Register (FR1, FR2, FR4) ----------
    [HttpGet] public IActionResult Register(bool tourist = false) => View(new RegisterPageVm { IsTourist = tourist });

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RegisterLocal([Bind(Prefix = "Local")] RegisterLocalVm vm)
    {
        if (!ModelState.IsValid) return View("Register", new RegisterPageVm { Local = vm });
        var user = new AppUser { UserName = vm.Phone, PhoneNumber = vm.Phone, FullName = vm.FullName,
                                 CustomerType = CustomerType.Local, IsVerified = false };
        return await CreateCustomer(user, vm.Password, new RegisterPageVm { Local = vm });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RegisterTourist([Bind(Prefix = "Tourist")] RegisterTouristVm vm)
    {
        if (!ModelState.IsValid) return View("Register", new RegisterPageVm { IsTourist = true, Tourist = vm });
        var user = new AppUser { UserName = vm.Email, Email = vm.Email, FullName = vm.FullName, CustomerType = CustomerType.ForeignTourist,
                                 PassportNumber = vm.PassportNumber.ToUpperInvariant(), Nationality = vm.Nationality, IsVerified = false };
        return await CreateCustomer(user, vm.Password, new RegisterPageVm { IsTourist = true, Tourist = vm });
    }

    private async Task<IActionResult> CreateCustomer(AppUser user, string password, RegisterPageVm page)
    {
        // FR4: phone / email must be unique, even if the old account was deactivated (Identity enforces unique UserName).
        var result = await users.CreateAsync(user, password);
        if (!result.Succeeded)
        {
            foreach (var e in result.Errors)
                ModelState.AddModelError("", e.Code is "DuplicateUserName" or "DuplicateEmail" ? loc["Err.Duplicate"].Value : e.Description);
            return View("Register", page);
        }
        await users.AddToRoleAsync(user, Roles.Customer);
        IssueCode(user.Id);
        return RedirectToAction(nameof(Verify), new { userId = user.Id });
    }

    // ---------- Verification code (FR3): 6 digits, 5 minutes, 5 attempts ----------
    private string IssueCode(string userId)
    {
        var code = Random.Shared.Next(0, 1_000_000).ToString("D6");
        cache.Set(Key(userId), new PendingCode { Code = code, Expires = DateTime.UtcNow.AddMinutes(5) }, TimeSpan.FromMinutes(6));
        TempData["DemoCode"] = code;           // SMS / email are simulated (A-03), so the code is shown on screen
        return code;
    }

    [HttpGet] public IActionResult Verify(string userId) => View(new VerifyVm { UserId = userId, DemoCode = TempData["DemoCode"] as string });

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Verify(VerifyVm vm)
    {
        var user = await users.FindByIdAsync(vm.UserId);
        if (user is null) return RedirectToAction(nameof(Login));
        if (!cache.TryGetValue(Key(user.Id), out PendingCode? pending) || pending is null || pending.Expires < DateTime.UtcNow || pending.Attempts >= 5)
        {
            ModelState.AddModelError("", loc["Err.CodeExpired"].Value);
            IssueCode(user.Id); vm.DemoCode = TempData["DemoCode"] as string;       // a fresh code is issued
            return View(vm);
        }
        pending.Attempts++;
        if (pending.Code != vm.Code?.Trim()) { ModelState.AddModelError("", loc["Err.CodeWrong"].Value); return View(vm); }

        cache.Remove(Key(user.Id));
        user.IsVerified = true;
        await users.UpdateAsync(user);
        await signIn.SignInAsync(user, isPersistent: false);
        return await HomeFor(user);
    }
}

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using SaigonBite.Web.ViewModels;

namespace SaigonBite.Web.Controllers.Admin;

[Authorize(Roles = Roles.Admin)]                   // FR6: Admin only
public class UsersController(UserManager<AppUser> users, SaigonBiteDbContext db, IStringLocalizer<SharedResource> loc) : Controller
{
    public async Task<IActionResult> Index(string? q)
    {
        var query = users.Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q)) query = query.Where(u => u.FullName.Contains(q) || u.UserName!.Contains(q) || u.Email!.Contains(q));
        var list = await query.OrderBy(u => u.FullName).ToListAsync();
        var hubs = await db.Set<Hub>().AsNoTracking().ToDictionaryAsync(h => h.Id, h => h.Name);

        var rows = new List<UserRow>();
        foreach (var u in list)
        {
            var role = (await users.GetRolesAsync(u)).FirstOrDefault() ?? "";
            rows.Add(new UserRow(u.Id, u.FullName, role, u.Email ?? u.UserName ?? "", u.HubId is { } h && hubs.TryGetValue(h, out var n) ? n : null, u.IsActive));
        }
        return View(new UserListVm { Users = rows, Q = q });
    }

    private async Task<List<SelectListItem>> HubOptions() =>
        await db.Set<Hub>().AsNoTracking().OrderBy(h => h.Name).Select(h => new SelectListItem(h.Name, h.Id.ToString())).ToListAsync();

    public async Task<IActionResult> Create() => View(new CreateStaffVm { Hubs = await HubOptions() });

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CreateStaffVm vm)
    {
        if (vm.Role == Roles.KitchenStaff && vm.HubId is null) ModelState.AddModelError(nameof(vm.HubId), loc["Err.HubRequired"].Value);   // exactly one hub (FR6)
        if (vm.Role is not (Roles.KitchenStaff or Roles.Shipper or Roles.Admin)) ModelState.AddModelError(nameof(vm.Role), loc["Err.RoleInvalid"].Value);
        if (ModelState.IsValid)
        {
            var user = new AppUser { UserName = vm.Email, Email = vm.Email, EmailConfirmed = true, FullName = vm.FullName,
                                     HubId = vm.Role == Roles.KitchenStaff ? vm.HubId : null };
            var r = await users.CreateAsync(user, vm.Password);
            if (r.Succeeded) { await users.AddToRoleAsync(user, vm.Role); return RedirectToAction(nameof(Index)); }
            foreach (var e in r.Errors) ModelState.AddModelError("", e.Code is "DuplicateUserName" or "DuplicateEmail" ? loc["Err.Duplicate"].Value : e.Description);
        }
        vm.Hubs = await HubOptions();
        return View(vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SetActive(string id, bool active)
    {
        var user = await users.FindByIdAsync(id);
        if (user is null) return NotFound();
        if (user.Id == users.GetUserId(User)) return RedirectToAction(nameof(Index));   // an Admin cannot lock themselves out
        user.IsActive = active;                                                          // FR6: deactivate / reactivate, never delete
        await users.UpdateAsync(user);
        return RedirectToAction(nameof(Index));
    }
}

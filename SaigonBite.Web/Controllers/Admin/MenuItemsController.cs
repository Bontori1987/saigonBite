using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using SaigonBite.Web.Services.Menu;
using SaigonBite.Web.ViewModels;

namespace SaigonBite.Web.Controllers.Admin;

[Authorize(Roles = "Admin")]                       // NFR4: server-side role check
public class MenuItemsController(IMenuService menu, IBrandService brands, IStringLocalizer<SharedResource> loc) : Controller
{
    public async Task<IActionResult> Index(string? q, int? brandId, string? category, bool? available) =>
        View(new MenuItemListVm
        {
            Items = await menu.SearchAsync(q, brandId, category, available),
            Q = q, BrandId = brandId, Category = category, Available = available,
            Brands = await brands.BrandOptionsAsync()
        });

    public async Task<IActionResult> Create() => View("Edit", new MenuItemFormVm { Brands = await brands.BrandOptionsAsync() });

    public async Task<IActionResult> Edit(int id)
    {
        var i = await menu.GetAsync(id);
        if (i is null) return NotFound();
        return View(new MenuItemFormVm
        {
            Id = i.Id, BrandId = i.BrandId, Category = i.Category, NameEn = i.NameEn, NameVi = i.NameVi,
            Price = i.Price, Description = i.Description, IsAvailable = i.IsAvailable,
            Brands = await brands.BrandOptionsAsync()
        });
    }

    [HttpPost, ValidateAntiForgeryToken]            // NFR4
    public async Task<IActionResult> Save(MenuItemFormVm vm)
    {
        if (ModelState.IsValid)
        {
            var r = await menu.SaveAsync(vm, User.Identity!.Name!);
            if (r.Ok) return RedirectToAction(nameof(Index));
            foreach (var (field, key) in r.Errors!) ModelState.AddModelError(field, loc[key].Value);
        }
        vm.Brands = await brands.BrandOptionsAsync();
        return View("Edit", vm);
    }

    public async Task<IActionResult> Delete(int id)
    {
        var i = await menu.GetAsync(id);
        return i is null ? NotFound() : View(i);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        await menu.SoftDeleteAsync(id, User.Identity!.Name!);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Toggle(int id, bool available)
    {
        await menu.SetAvailableAsync(id, available);
        return RedirectToAction(nameof(Index));
    }
}

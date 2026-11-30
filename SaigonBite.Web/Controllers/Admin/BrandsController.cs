using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using SaigonBite.Web.Services.Menu;
using SaigonBite.Web.ViewModels;

namespace SaigonBite.Web.Controllers.Admin;

[Authorize(Roles = "Admin")]
public class BrandsController(IBrandService brands, IStringLocalizer<SharedResource> loc) : Controller
{
    private async Task<BrandListVm> ListVm(BrandFormVm? form = null)
    {
        form ??= new BrandFormVm();
        form.AllHubs = await brands.HubOptionsAsync();
        return new BrandListVm { Brands = await brands.ListAsync(), Form = form };
    }

    public async Task<IActionResult> Index() => View(await ListVm());

    public async Task<IActionResult> Edit(int id)
    {
        var form = await brands.GetFormAsync(id);
        return form is null ? NotFound() : View("Index", await ListVm(form));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(BrandFormVm vm)
    {
        if (ModelState.IsValid)
        {
            var r = await brands.SaveAsync(vm, User.Identity!.Name!);
            if (r.Ok) return RedirectToAction(nameof(Index));
            foreach (var (field, key) in r.Errors!) ModelState.AddModelError(field, loc[key].Value);
        }
        return View("Index", await ListVm(vm));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        await brands.SoftDeleteAsync(id, User.Identity!.Name!);
        return RedirectToAction(nameof(Index));
    }
}

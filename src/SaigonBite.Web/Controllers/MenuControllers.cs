using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using SaigonBite.Business.Common;
using SaigonBite.Business.Menu;
using SaigonBite.Web.Infrastructure;
using SaigonBite.Web.ViewModels;

namespace SaigonBite.Web.Controllers;

/// <summary>UC3 Manage Menu items (523K0043). Presentation only: role check, form, service call, view (NFR2, NFR4).</summary>
[Authorize(Roles = Roles.Admin)]
[Route("admin/menu")]
public sealed class MenuItemsController : Controller
{
    private readonly IMenuService _menu;
    private readonly IBrandService _brands;
    private readonly IStringLocalizer<SharedResource> _l;

    public MenuItemsController(IMenuService menu, IBrandService brands, IStringLocalizer<SharedResource> l)
    {
        _menu = menu;
        _brands = brands;
        _l = l;
    }

    private async Task<List<SelectListItem>> BrandItems() =>
        (await _brands.BrandOptionsAsync()).Select(b => new SelectListItem(b.Name, b.Id.ToString())).ToList();

    /// <summary>
    /// FR14. page and pageSize are nullable so an old link without them still works: the service
    /// falls back to page 1 and PageInfo.DefaultSize.
    /// </summary>
    [HttpGet("")]
    public async Task<IActionResult> Index(string? q, int? brandId, string? category, bool? available,
                                           int? page, int? pageSize)
    {
        var result = await _menu.SearchAsync(q, brandId, category, available,
                                             PageInfo.CleanPage(page), PageInfo.CleanSize(pageSize));
        return View(new MenuItemListVm
        {
            Items = result.Items,
            Page = result.Info,
            Q = q, BrandId = brandId, Category = category, Available = available,
            Brands = await BrandItems()
        });
    }

    [HttpGet("create")]
    public async Task<IActionResult> Create() => View("Edit", new MenuItemFormVm { Brands = await BrandItems() });

    [HttpGet("{id:int}/edit")]
    public async Task<IActionResult> Edit(int id)
    {
        var i = await _menu.GetAsync(id);
        if (i is null) return NotFound();
        return View(new MenuItemFormVm
        {
            Id = i.Id, BrandId = i.BrandId, Category = i.Category, NameEn = i.NameEn, NameVi = i.NameVi,
            Price = i.Price, IsAvailable = i.IsAvailable, Brands = await BrandItems()
        });
    }

    [HttpPost("save")]
    public async Task<IActionResult> Save(MenuItemFormVm vm)
    {
        if (ModelState.IsValid)
        {
            var r = await _menu.SaveAsync(vm.ToInput(), User.ToActor());
            if (r.Succeeded) return RedirectToAction(nameof(Index));
            ModelState.AddServiceErrors(r, _l);
        }
        else
        {
            ModelState.LocalizeErrors(_l);
        }
        vm.Brands = await BrandItems();
        return View("Edit", vm);
    }

    [HttpGet("{id:int}/delete")]
    public async Task<IActionResult> Delete(int id)
    {
        var i = await _menu.GetAsync(id);
        return i is null ? NotFound() : View(i);
    }

    [HttpPost("delete")]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        await _menu.SoftDeleteAsync(id, User.ToActor());
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("toggle")]
    public async Task<IActionResult> Toggle(int id, bool available)
    {
        await _menu.SetAvailableAsync(id, available, User.ToActor());
        return RedirectToAction(nameof(Index));
    }
}

/// <summary>UC3 Manage Brands (523K0043): which hubs run which brand (A-11), soft delete (FR17).</summary>
[Authorize(Roles = Roles.Admin)]
[Route("admin/brands")]
public sealed class BrandsController : Controller
{
    private readonly IBrandService _brands;
    private readonly IStringLocalizer<SharedResource> _l;

    public BrandsController(IBrandService brands, IStringLocalizer<SharedResource> l)
    {
        _brands = brands;
        _l = l;
    }

    private async Task<BrandListVm> ListVm(BrandFormVm? form = null)
    {
        form ??= new BrandFormVm();
        form.AllHubs = (await _brands.HubOptionsAsync()).Select(h => new SelectListItem(h.Name, h.Id.ToString())).ToList();
        return new BrandListVm { Brands = await _brands.ListAsync(), Form = form };
    }

    [HttpGet("")]
    public async Task<IActionResult> Index() => View(await ListVm());

    [HttpGet("{id:int}/edit")]
    public async Task<IActionResult> Edit(int id)
    {
        var f = await _brands.GetInputAsync(id);
        if (f is null) return NotFound();
        return View("Index", await ListVm(new BrandFormVm { Id = f.Id, Name = f.Name, Description = f.Description, HubIds = f.HubIds }));
    }

    [HttpPost("save")]
    public async Task<IActionResult> Save(BrandFormVm vm)
    {
        if (ModelState.IsValid)
        {
            var r = await _brands.SaveAsync(vm.ToInput(), User.ToActor());
            if (r.Succeeded) return RedirectToAction(nameof(Index));
            ModelState.AddServiceErrors(r, _l);
        }
        else
        {
            ModelState.LocalizeErrors(_l);
        }
        return View("Index", await ListVm(vm));
    }

    [HttpPost("delete")]
    public async Task<IActionResult> Delete(int id)
    {
        await _brands.SoftDeleteAsync(id, User.ToActor());
        return RedirectToAction(nameof(Index));
    }
}

/// <summary>FR18: a customer browses the menu of one hub. Only that hub's brands are shown (BR12).</summary>
[Authorize]
[Route("hubs/{hubId:int}/menu")]
public sealed class HubMenuController : Controller
{
    private readonly IMenuService _menu;
    private readonly Business.Hubs.IHubService _hubs;

    public HubMenuController(IMenuService menu, Business.Hubs.IHubService hubs)
    {
        _menu = menu;
        _hubs = hubs;
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(int hubId, string? q, string? category)
    {
        var hub = await _hubs.GetDetailAsync(hubId);
        if (hub is null || !hub.IsActive) return NotFound();
        var items = await _menu.HubMenuAsync(hubId, q, category);
        return View(new HubMenuVm
        {
            HubId = hubId, HubName = hub.Name, Q = q, Category = category, Items = items,
            Categories = items.Select(i => i.Category).Distinct().OrderBy(c => c).ToList()
        });
    }
}

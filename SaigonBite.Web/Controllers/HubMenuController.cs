using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SaigonBite.Web.Services.Menu;
using SaigonBite.Web.ViewModels;

namespace SaigonBite.Web.Controllers;

[AllowAnonymous]                                    // FR18: customers browse a hub's menu
public class HubMenuController(IMenuService menu, SaigonBiteDbContext db) : Controller
{
    public async Task<IActionResult> Index(int hubId, string? q, string? category)
    {
        var hub = await db.Set<Hub>().AsNoTracking().FirstOrDefaultAsync(h => h.Id == hubId && h.IsActive);
        if (hub is null) return NotFound();
        var items = await menu.HubMenuAsync(hubId, q, category);
        return View(new HubMenuVm
        {
            HubId = hubId, HubName = hub.Name, Q = q, Category = category, Items = items,
            Categories = items.Select(i => i.Category).Distinct().OrderBy(c => c).ToList()
        });
    }
}

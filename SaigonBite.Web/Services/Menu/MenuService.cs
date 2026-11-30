using Microsoft.EntityFrameworkCore;
using SaigonBite.Web.ViewModels;

namespace SaigonBite.Web.Services.Menu;

public sealed record ServiceResult(bool Ok, IReadOnlyDictionary<string, string>? Errors = null)
{
    public static ServiceResult Success() => new(true);
    public static ServiceResult Fail(string field, string errorKey) => new(false, new Dictionary<string, string> { [field] = errorKey });
}

public interface IMenuService
{
    Task<List<MenuItem>> SearchAsync(string? q, int? brandId, string? category, bool? available);
    Task<MenuItem?> GetAsync(int id);
    Task<ServiceResult> SaveAsync(MenuItemFormVm vm, string actor);
    Task<ServiceResult> SoftDeleteAsync(int id, string actor);
    Task<ServiceResult> SetAvailableAsync(int id, bool available);
    Task<List<MenuItem>> HubMenuAsync(int hubId, string? q, string? category);
}

public sealed class MenuService(SaigonBiteDbContext db) : IMenuService
{
    public Task<List<MenuItem>> SearchAsync(string? q, int? brandId, string? category, bool? available)
    {
        var query = db.Set<MenuItem>().AsNoTracking().Include(i => i.Brand)
                      .Where(i => !i.IsDeleted && !i.Brand!.IsDeleted);                    // FR15, FR17: the branch has NO global filter, so filter here
        if (!string.IsNullOrWhiteSpace(q)) query = query.Where(i => i.NameEn.Contains(q) || i.NameVi.Contains(q));
        if (brandId is not null) query = query.Where(i => i.BrandId == brandId);
        if (!string.IsNullOrWhiteSpace(category)) query = query.Where(i => i.Category == category);
        if (available is not null) query = query.Where(i => i.IsAvailable == available);
        return query.OrderBy(i => i.Brand!.Name).ThenBy(i => i.Category).ThenBy(i => i.NameEn).ToListAsync();
    }

    public Task<MenuItem?> GetAsync(int id) => db.Set<MenuItem>().Include(i => i.Brand).FirstOrDefaultAsync(i => i.Id == id && !i.IsDeleted);

    public async Task<ServiceResult> SaveAsync(MenuItemFormVm vm, string actor)
    {
        // FR14: price is a whole number of VND and greater than 0; category is required.
        if (vm.Price <= 0 || vm.Price != decimal.Truncate(vm.Price)) return ServiceResult.Fail(nameof(vm.Price), "Err.PriceInvalid");
        if (string.IsNullOrWhiteSpace(vm.Category)) return ServiceResult.Fail(nameof(vm.Category), "Err.CategoryRequired");
        if (!await db.Set<Brand>().AnyAsync(b => b.Id == vm.BrandId && !b.IsDeleted)) return ServiceResult.Fail(nameof(vm.BrandId), "Err.BrandRequired");

        MenuItem item;
        if (vm.Id == 0) { item = new MenuItem(); db.Set<MenuItem>().Add(item); }
        else item = await db.Set<MenuItem>().FirstOrDefaultAsync(i => i.Id == vm.Id && !i.IsDeleted) ?? throw new KeyNotFoundException();

        item.BrandId = vm.BrandId;
        item.Category = vm.Category.Trim();
        item.NameEn = vm.NameEn.Trim();
        item.NameVi = (vm.NameVi ?? "").Trim();
        item.Price = vm.Price;                 // FR16/BR17: only NEW orders see the new price; order lines keep their snapshot
        item.Description = vm.Description;
        item.IsAvailable = vm.IsAvailable;
        await db.SaveChangesAsync();
        // NFR7: call your audit service here, e.g. await audit.LogAsync(actor, "MenuItem.Save", item.Id);
        return ServiceResult.Success();
    }

    public async Task<ServiceResult> SoftDeleteAsync(int id, string actor)
    {
        var item = await db.Set<MenuItem>().FirstOrDefaultAsync(i => i.Id == id);
        if (item is null) return ServiceResult.Fail("Id", "Err.NotFound");
        item.IsDeleted = true; item.DeletedAt = DateTime.UtcNow; item.DeletedBy = actor;      // FR17
        await db.SaveChangesAsync();
        return ServiceResult.Success();
    }

    public async Task<ServiceResult> SetAvailableAsync(int id, bool available)
    {
        var item = await db.Set<MenuItem>().FirstOrDefaultAsync(i => i.Id == id);
        if (item is null) return ServiceResult.Fail("Id", "Err.NotFound");
        item.IsAvailable = available;
        await db.SaveChangesAsync();
        return ServiceResult.Success();
    }

    /// <summary>FR18: only brands linked to this hub; unavailable items are returned too so the view can grey them out.</summary>
    public Task<List<MenuItem>> HubMenuAsync(int hubId, string? q, string? category)
    {
        var query = db.Set<MenuItem>().AsNoTracking().Include(i => i.Brand)
                      .Where(i => !i.IsDeleted && !i.Brand!.IsDeleted && i.Brand.Hubs.Any(h => h.Id == hubId));   // BR12: only brands this hub operates
        if (!string.IsNullOrWhiteSpace(q)) query = query.Where(i => i.NameEn.Contains(q) || i.NameVi.Contains(q));
        if (!string.IsNullOrWhiteSpace(category)) query = query.Where(i => i.Category == category);
        return query.OrderBy(i => i.Brand!.Name).ThenBy(i => i.Category).ThenBy(i => i.NameEn).ToListAsync();
    }
}

public interface IBrandService
{
    Task<List<Brand>> ListAsync();
    Task<BrandFormVm?> GetFormAsync(int id);
    Task<ServiceResult> SaveAsync(BrandFormVm vm, string actor);
    Task<ServiceResult> SoftDeleteAsync(int id, string actor);
    Task<List<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem>> HubOptionsAsync();
    Task<List<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem>> BrandOptionsAsync();
}

public sealed class BrandService(SaigonBiteDbContext db) : IBrandService
{
    public Task<List<Brand>> ListAsync() =>
        db.Set<Brand>().AsNoTracking().Include(b => b.Hubs).Include(b => b.MenuItems).Where(b => !b.IsDeleted).OrderBy(b => b.Name).ToListAsync();

    public async Task<BrandFormVm?> GetFormAsync(int id)
    {
        var b = await db.Set<Brand>().AsNoTracking().Include(x => x.Hubs).FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
        return b is null ? null : new BrandFormVm { Id = b.Id, Name = b.Name, Description = b.Description, HubIds = b.Hubs.Select(h => h.Id).ToList() };
    }

    public async Task<ServiceResult> SaveAsync(BrandFormVm vm, string actor)
    {
        var name = vm.Name.Trim();
        if (await db.Set<Brand>().AnyAsync(b => b.Name == name && b.Id != vm.Id && !b.IsDeleted)) return ServiceResult.Fail(nameof(vm.Name), "Err.BrandDuplicate");

        Brand brand;
        if (vm.Id == 0) { brand = new Brand(); db.Set<Brand>().Add(brand); }
        else brand = await db.Set<Brand>().Include(b => b.Hubs).FirstOrDefaultAsync(b => b.Id == vm.Id && !b.IsDeleted) ?? throw new KeyNotFoundException();

        brand.Name = name; brand.Description = vm.Description;
        brand.Hubs.RemoveAll(h => !vm.HubIds.Contains(h.Id));                                      // unlink (A1): gone from that hub only (HUB_BRAND row removed)
        var toLink = await db.Set<Hub>().Where(h => vm.HubIds.Contains(h.Id) && h.IsActive).ToListAsync();
        foreach (var hub in toLink.Where(h => brand.Hubs.All(x => x.Id != h.Id)))
            brand.Hubs.Add(hub);                                                                   // many-to-many through HUB_BRAND (A-11)
        await db.SaveChangesAsync();
        return ServiceResult.Success();
    }

    public async Task<ServiceResult> SoftDeleteAsync(int id, string actor)
    {
        var brand = await db.Set<Brand>().FirstOrDefaultAsync(b => b.Id == id);
        if (brand is null) return ServiceResult.Fail("Id", "Err.NotFound");
        brand.IsDeleted = true; brand.DeletedAt = DateTime.UtcNow; brand.DeletedBy = actor;       // FR17
        await db.SaveChangesAsync();
        return ServiceResult.Success();
    }

    public Task<List<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem>> HubOptionsAsync() =>
        db.Set<Hub>().AsNoTracking().Where(h => h.IsActive).OrderBy(h => h.Name)
          .Select(h => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem(h.Name, h.Id.ToString())).ToListAsync();

    public Task<List<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem>> BrandOptionsAsync() =>
        db.Set<Brand>().AsNoTracking().Where(b => !b.IsDeleted).OrderBy(b => b.Name)
          .Select(b => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem(b.Name, b.Id.ToString())).ToListAsync();
}

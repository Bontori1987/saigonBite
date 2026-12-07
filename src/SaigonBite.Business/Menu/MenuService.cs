// ---------------------------------------------------------------------------
// UC3 Manage Menu & Brands (owner 523K0043, M3). FR14-FR18.
// Ported from M3's branch (feat/uc3-uc5-uc6-menu-accounts-deliveries) onto the shared skeleton:
// AppDbContext with its soft-delete query filters, int user ids (USERS), and the audit log (NFR7).
// Business rules only; no HTTP here.
// ---------------------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using SaigonBite.Business.Auditing;
using SaigonBite.Business.Common;
using SaigonBite.Data;
using SaigonBite.Data.Entities;

namespace SaigonBite.Business.Menu;

public sealed record MenuItemRow(int Id, int BrandId, string BrandName, string Category, string NameEn, string NameVi, decimal Price, bool IsAvailable);

/// <summary>What the Admin typed into the menu item form.</summary>
public sealed class MenuItemInput
{
    public int Id { get; set; }
    public int BrandId { get; set; }
    public string Category { get; set; } = "";
    public string NameEn { get; set; } = "";
    public string? NameVi { get; set; }
    public decimal Price { get; set; }
    public bool IsAvailable { get; set; } = true;
}

public sealed record OptionItem(int Id, string Name);

public interface IMenuService
{
    /// <summary>
    /// FR14: the Admin menu list, one page at a time. The hub seed alone puts 300 rows in this
    /// table, so the page is cut in SQL rather than in the view - otherwise every visit would read
    /// the whole table to show ten rows (NFR1).
    /// </summary>
    Task<PagedList<MenuItemRow>> SearchAsync(string? q, int? brandId, string? category, bool? available,
                                             int page, int pageSize);
    Task<MenuItemRow?> GetAsync(int id);
    Task<ServiceResult> SaveAsync(MenuItemInput input, Actor actor);
    Task<ServiceResult> SoftDeleteAsync(int id, Actor actor);
    Task<ServiceResult> SetAvailableAsync(int id, bool available, Actor actor);

    /// <summary>FR18: only brands linked to this hub; unavailable items are returned too so the view can grey them out.</summary>
    Task<IReadOnlyList<MenuItemRow>> HubMenuAsync(int hubId, string? q, string? category);
}

public sealed class MenuService : IMenuService
{
    private readonly AppDbContext _db;
    private readonly IAuditService _audit;
    private readonly IClock _clock;

    public MenuService(AppDbContext db, IAuditService audit, IClock clock)
    {
        _db = db;
        _audit = audit;
        _clock = clock;
    }

    private static MenuItemRow Row(MenuItem i) => new(i.Id, i.BrandId, i.Brand!.Name, i.Category, i.NameEn, i.NameVi, i.Price, i.IsAvailable);

    public async Task<PagedList<MenuItemRow>> SearchAsync(string? q, int? brandId, string? category, bool? available,
                                                          int page, int pageSize)
    {
        // The DbContext filters out soft-deleted items and brands (FR15, FR17).
        var query = _db.MenuItems.AsNoTracking().Include(i => i.Brand).AsQueryable();
        if (!string.IsNullOrWhiteSpace(q)) query = query.Where(i => i.NameEn.Contains(q) || i.NameVi.Contains(q));
        if (brandId is not null) query = query.Where(i => i.BrandId == brandId);
        if (!string.IsNullOrWhiteSpace(category)) query = query.Where(i => i.Category == category);
        if (available is not null) query = query.Where(i => i.IsAvailable == available);

        // Counted after the filters and before the page, so "57 rows" means 57 matches, not 300 items.
        var total = await query.CountAsync();

        // Clamped here as well as in the controller: a service must not trust its caller to have
        // sanitised the page size, or a direct call could ask for every row.
        pageSize = PageInfo.CleanSize(pageSize);
        page = PageInfo.CleanPage(page);

        // A page past the end is pulled back to the last real page, so deleting the only row on
        // page 4 does not leave the Admin staring at an empty table with no way back.
        var info = new PageInfo(page, pageSize, total);
        if (page > info.TotalPages) info = info with { Page = info.TotalPages };

        var items = await query
            .OrderBy(i => i.Brand!.Name).ThenBy(i => i.Category).ThenBy(i => i.NameEn)
            .Skip((info.Page - 1) * info.PageSize).Take(info.PageSize)
            .ToListAsync();

        return new PagedList<MenuItemRow>(items.Select(Row).ToList(), info);
    }

    public async Task<MenuItemRow?> GetAsync(int id)
    {
        var i = await _db.MenuItems.AsNoTracking().Include(x => x.Brand).FirstOrDefaultAsync(x => x.Id == id);
        return i is null ? null : Row(i);
    }

    public async Task<ServiceResult> SaveAsync(MenuItemInput input, Actor actor)
    {
        // FR14: price is a whole number of VND and greater than 0; category is required.
        if (input.Price <= 0 || input.Price != decimal.Truncate(input.Price)) return ServiceResult.Fail(nameof(input.Price), "Err.PriceInvalid");
        if (string.IsNullOrWhiteSpace(input.Category)) return ServiceResult.Fail(nameof(input.Category), "Err.CategoryRequired");
        if (!await _db.Brands.AnyAsync(b => b.Id == input.BrandId)) return ServiceResult.Fail(nameof(input.BrandId), "Err.BrandRequired");

        MenuItem item;
        object? before = null;
        if (input.Id == 0)
        {
            item = new MenuItem();
            _db.MenuItems.Add(item);
        }
        else
        {
            item = await _db.MenuItems.FirstOrDefaultAsync(i => i.Id == input.Id) ?? throw new KeyNotFoundException();
            before = new { item.BrandId, item.Category, item.NameEn, item.NameVi, item.Price, item.IsAvailable };
        }

        item.BrandId = input.BrandId;
        item.Category = input.Category.Trim();
        item.NameEn = input.NameEn.Trim();
        item.NameVi = (input.NameVi ?? "").Trim();
        item.Price = input.Price;          // FR16 / BR17: only NEW orders see the new price; order lines keep their stored price
        item.IsAvailable = input.IsAvailable;

        await using var tx = await _db.Database.BeginTransactionAsync();
        await _db.SaveChangesAsync();      // the id of a new item exists only after this insert
        _audit.Record(actor, nameof(MenuItem), item.Id.ToString(), before is null ? "Create" : "Update", before,
                      new { item.BrandId, item.Category, item.NameEn, item.NameVi, item.Price, item.IsAvailable });
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> SoftDeleteAsync(int id, Actor actor)
    {
        var item = await _db.MenuItems.FirstOrDefaultAsync(i => i.Id == id);
        if (item is null) return ServiceResult.Fail("Id", "Err.NotFound");
        item.IsDeleted = true;             // FR17: orders and report R1 still find it
        _audit.Record(actor, nameof(MenuItem), id.ToString(), "Delete", new { IsDeleted = false }, new { IsDeleted = true });
        await _db.SaveChangesAsync();
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> SetAvailableAsync(int id, bool available, Actor actor)
    {
        var item = await _db.MenuItems.FirstOrDefaultAsync(i => i.Id == id);
        if (item is null) return ServiceResult.Fail("Id", "Err.NotFound");
        var was = item.IsAvailable;
        item.IsAvailable = available;
        _audit.Record(actor, nameof(MenuItem), id.ToString(), "Update", new { IsAvailable = was }, new { IsAvailable = available });
        await _db.SaveChangesAsync();
        return ServiceResult.Ok();
    }

    public async Task<IReadOnlyList<MenuItemRow>> HubMenuAsync(int hubId, string? q, string? category)
    {
        // BR12: only brands this hub operates.
        var query = _db.MenuItems.AsNoTracking().Include(i => i.Brand)
                       .Where(i => i.Brand!.HubBrands.Any(hb => hb.HubId == hubId));
        if (!string.IsNullOrWhiteSpace(q)) query = query.Where(i => i.NameEn.Contains(q) || i.NameVi.Contains(q));
        if (!string.IsNullOrWhiteSpace(category)) query = query.Where(i => i.Category == category);
        var items = await query.OrderBy(i => i.Brand!.Name).ThenBy(i => i.Category).ThenBy(i => i.NameEn).ToListAsync();
        return items.Select(Row).ToList();
    }
}

// ------------------------------------------------------------------ brands

public sealed record BrandRow(int Id, string Name, string Description, int HubCount, int ItemCount);

public sealed class BrandInput
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public List<int> HubIds { get; set; } = new();
}

public interface IBrandService
{
    Task<IReadOnlyList<BrandRow>> ListAsync();
    Task<BrandInput?> GetInputAsync(int id);
    Task<ServiceResult> SaveAsync(BrandInput input, Actor actor);
    Task<ServiceResult> SoftDeleteAsync(int id, Actor actor);
    Task<IReadOnlyList<OptionItem>> HubOptionsAsync();
    Task<IReadOnlyList<OptionItem>> BrandOptionsAsync();
}

public sealed class BrandService : IBrandService
{
    private readonly AppDbContext _db;
    private readonly IAuditService _audit;
    private readonly IClock _clock;

    public BrandService(AppDbContext db, IAuditService audit, IClock clock)
    {
        _db = db;
        _audit = audit;
        _clock = clock;
    }

    public async Task<IReadOnlyList<BrandRow>> ListAsync() =>
        await _db.Brands.AsNoTracking().OrderBy(b => b.Name)
            .Select(b => new BrandRow(b.Id, b.Name, b.Description, b.HubBrands.Count(), b.MenuItems.Count())).ToListAsync();

    public async Task<BrandInput?> GetInputAsync(int id)
    {
        var b = await _db.Brands.AsNoTracking().Include(x => x.HubBrands).FirstOrDefaultAsync(x => x.Id == id);
        return b is null ? null : new BrandInput { Id = b.Id, Name = b.Name, Description = b.Description, HubIds = b.HubBrands.Select(h => h.HubId).ToList() };
    }

    public async Task<ServiceResult> SaveAsync(BrandInput input, Actor actor)
    {
        var name = (input.Name ?? "").Trim();
        if (name.Length == 0) return ServiceResult.Fail(nameof(input.Name), "Err.NameRequired");
        // BRAND.Name is unique, soft-deleted brands included (their history keeps the name).
        if (await _db.Brands.IgnoreQueryFilters().AnyAsync(b => b.Name == name && b.Id != input.Id))
            return ServiceResult.Fail(nameof(input.Name), "Err.BrandDuplicate");

        Brand brand;
        object? before = null;
        if (input.Id == 0)
        {
            brand = new Brand();
            _db.Brands.Add(brand);
        }
        else
        {
            brand = await _db.Brands.Include(b => b.HubBrands).FirstOrDefaultAsync(b => b.Id == input.Id) ?? throw new KeyNotFoundException();
            before = new { brand.Name, brand.Description, HubIds = brand.HubBrands.Select(h => h.HubId).OrderBy(x => x).ToList() };
        }

        brand.Name = name;
        brand.Description = (input.Description ?? "").Trim();

        // Unlinking a hub removes the brand from that hub only (A1); linking is many-to-many through HUB_BRAND (A-11).
        var wanted = input.HubIds.Distinct().ToHashSet();
        brand.HubBrands.RemoveAll(hb => !wanted.Contains(hb.HubId));
        var activeHubIds = await _db.Hubs.Where(h => wanted.Contains(h.Id)).Select(h => h.Id).ToListAsync();
        foreach (var hubId in activeHubIds.Where(h => brand.HubBrands.All(hb => hb.HubId != h)))
            brand.HubBrands.Add(new HubBrand { HubId = hubId });

        await using var tx = await _db.Database.BeginTransactionAsync();
        await _db.SaveChangesAsync();
        _audit.Record(actor, nameof(Brand), brand.Id.ToString(), before is null ? "Create" : "Update", before,
                      new { brand.Name, brand.Description, HubIds = activeHubIds.OrderBy(x => x).ToList() });
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> SoftDeleteAsync(int id, Actor actor)
    {
        var brand = await _db.Brands.Include(b => b.HubBrands).FirstOrDefaultAsync(b => b.Id == id);
        if (brand is null) return ServiceResult.Fail("Id", "Err.NotFound");
        brand.HubBrands.Clear();           // a deleted brand stops being offered and listed by every hub (BR12)
        brand.IsDeleted = true;            // FR17
        brand.DeletedAt = _clock.Now;
        _audit.Record(actor, nameof(Brand), id.ToString(), "Delete", new { IsDeleted = false }, new { IsDeleted = true });
        await _db.SaveChangesAsync();
        return ServiceResult.Ok();
    }

    public async Task<IReadOnlyList<OptionItem>> HubOptionsAsync() =>
        await _db.Hubs.AsNoTracking().OrderBy(h => h.Name).Select(h => new OptionItem(h.Id, h.Name)).ToListAsync();

    public async Task<IReadOnlyList<OptionItem>> BrandOptionsAsync() =>
        await _db.Brands.AsNoTracking().OrderBy(b => b.Name).Select(b => new OptionItem(b.Id, b.Name)).ToListAsync();
}

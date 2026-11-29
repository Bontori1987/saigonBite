using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SaigonBite.Business.Auditing;
using SaigonBite.Business.Common;
using SaigonBite.Business.Options;
using SaigonBite.Data;
using SaigonBite.Data.Entities;

namespace SaigonBite.Business.Hubs;

/// <summary>UC2 Manage Hubs &amp; Capacity (owner 523C0007): full CRUD with soft delete. FR8-FR11, BR8, BR17, NFR5, NFR7.</summary>
public interface IHubService
{
    Task<HubListPage> ListAsync(string? search, HubListFilter filter);
    Task<HubDetail?> GetDetailAsync(int id);
    Task<HubInput?> GetInputAsync(int id);
    Task<IReadOnlyList<BrandOption>> GetBrandOptionsAsync();
    Task<ServiceResult<int>> CreateAsync(HubInput input, Actor actor);
    Task<ServiceResult> UpdateAsync(int id, HubInput input, Actor actor);
    Task<int> CountUnfinishedOrdersAsync(int id);
    Task<ServiceResult> DeactivateAsync(int id, Actor actor);
}

public sealed class HubService : IHubService
{
    public const string ConcurrencyMessage = "This hub was just updated by someone else. Please refresh and try again.";

    private readonly AppDbContext _db;
    private readonly IHubLoadCalculator _load;
    private readonly IAuditService _audit;
    private readonly IClock _clock;
    private readonly PricingPolicy _policy;

    public HubService(AppDbContext db, IHubLoadCalculator load, IAuditService audit, IClock clock, IOptions<PricingPolicy> policy)
    {
        _db = db;
        _load = load;
        _audit = audit;
        _clock = clock;
        _policy = policy.Value;
    }

    // ------------------------------------------------------------------ Read (FR9)
    public async Task<HubListPage> ListAsync(string? search, HubListFilter filter)
    {
        // The Admin list shows deactivated hubs too, so it opts out of the soft-delete filter.
        var all = _db.Hubs.IgnoreQueryFilters().AsNoTracking();
        var activeCount = await all.CountAsync(h => h.IsActive);
        var deactivatedCount = await all.CountAsync(h => !h.IsActive);

        var q = all.Where(h => h.IsActive == (filter == HubListFilter.Active));
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            q = q.Where(h => h.Name.Contains(s) || h.District.Contains(s) || h.StreetAddress.Contains(s));
        }

        var hubs = await q.OrderBy(h => h.Name)
            .Select(h => new
            {
                h.Id, h.Name, h.District, h.StreetAddress, h.KitchenCapacity, h.IsActive, h.DeactivatedAt,
                Brands = h.HubBrands.Select(b => b.Brand!.Name).OrderBy(n => n).ToList()
            })
            .ToListAsync();

        var loads = await _load.GetLoadsAsync(hubs.Select(h => h.Id));
        var items = hubs.Select(h => new HubListItem(h.Id, h.Name, h.District, h.StreetAddress, h.KitchenCapacity, h.IsActive,
                                                     h.DeactivatedAt, h.Brands, loads[h.Id])).ToList();
        return new HubListPage(items, activeCount, deactivatedCount);
    }

    public async Task<HubDetail?> GetDetailAsync(int id)
    {
        var h = await _db.Hubs.IgnoreQueryFilters().AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new
            {
                x.Id, x.Name, x.District, x.StreetAddress, x.Latitude, x.Longitude, x.KitchenCapacity, x.IsActive,
                x.DeactivatedAt, DeactivatedBy = x.DeactivatedBy != null ? x.DeactivatedBy.FullName : null, x.RowVersion,
                Brands = x.HubBrands.Select(b => b.Brand!.Name).OrderBy(n => n).ToList()
            })
            .FirstOrDefaultAsync();
        if (h is null) return null;

        var unfinished = OrderStatusRules.Unfinished;
        var byStatus = await _db.Orders.AsNoTracking()
            .Where(o => o.HubId == id && unfinished.Contains(o.Status))
            .GroupBy(o => o.Status)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToListAsync();

        return new HubDetail(h.Id, h.Name, h.District, h.StreetAddress, h.Latitude, h.Longitude, h.KitchenCapacity,
            h.IsActive, h.DeactivatedAt, h.DeactivatedBy, h.Brands, await _load.GetLoadAsync(id),
            byStatus.Sum(x => x.Count),
            OrderStatusRules.Unfinished.ToDictionary(s => s.ToString(), s => byStatus.FirstOrDefault(x => x.Key == s)?.Count ?? 0),
            Convert.ToBase64String(h.RowVersion));
    }

    public async Task<HubInput?> GetInputAsync(int id)
    {
        var h = await _db.Hubs.AsNoTracking().Include(x => x.HubBrands).FirstOrDefaultAsync(x => x.Id == id);
        if (h is null) return null;
        return new HubInput
        {
            Name = h.Name,
            District = h.District,
            StreetAddress = h.StreetAddress,
            Latitude = h.Latitude,
            Longitude = h.Longitude,
            KitchenCapacity = h.KitchenCapacity.ToString(CultureInfo.InvariantCulture),
            BrandIds = h.HubBrands.Select(b => b.BrandId).ToList(),
            RowVersion = Convert.ToBase64String(h.RowVersion)
        };
    }

    public async Task<IReadOnlyList<BrandOption>> GetBrandOptionsAsync() =>
        await _db.Brands.AsNoTracking().OrderBy(b => b.Name).Select(b => new BrandOption(b.Id, b.Name)).ToListAsync();

    // ------------------------------------------------------------------ Create (FR8)
    public async Task<ServiceResult<int>> CreateAsync(HubInput input, Actor actor)
    {
        var (result, capacity) = await ValidateAsync(input, excludeId: null);
        if (!result.Succeeded) return ServiceResult<int>.From(result);

        var hub = new Hub
        {
            Name = Clean(input.Name),
            District = input.District!,
            StreetAddress = Clean(input.StreetAddress),
            Latitude = input.Latitude!.Value,
            Longitude = input.Longitude!.Value,
            KitchenCapacity = capacity,
            IsActive = true,
            HubBrands = input.BrandIds.Distinct().Select(b => new HubBrand { BrandId = b }).ToList()
        };
        // The hub id exists only after the insert, so the hub and its audit row are saved in one transaction:
        // if either fails, neither is kept (UC2 E5).
        await using var tx = await _db.Database.BeginTransactionAsync();
        _db.Hubs.Add(hub);
        await _db.SaveChangesAsync();
        _audit.Record(actor, nameof(Hub), hub.Id.ToString(), "Create", null, await DescribeAsync(hub));
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        return ServiceResult<int>.Ok(hub.Id);
    }

    // ------------------------------------------------------------------ Update (FR10)
    public async Task<ServiceResult> UpdateAsync(int id, HubInput input, Actor actor)
    {
        var hub = await _db.Hubs.Include(h => h.HubBrands).FirstOrDefaultAsync(h => h.Id == id);
        if (hub is null) return ServiceResult.Fail("", "This hub does not exist or has been deactivated.");

        var (result, capacity) = await ValidateAsync(input, excludeId: id);
        if (!result.Succeeded) return result;

        var before = await DescribeAsync(hub);

        // NFR5: compare against the RowVersion the Admin loaded. Touching KitchenCapacity forces an UPDATE of the
        // HUB row even when only brands changed, so the concurrency check always runs.
        if (!string.IsNullOrEmpty(input.RowVersion))
            _db.Entry(hub).Property(h => h.RowVersion).OriginalValue = Convert.FromBase64String(input.RowVersion);

        hub.Name = Clean(input.Name);
        hub.District = input.District!;
        hub.StreetAddress = Clean(input.StreetAddress);
        hub.Latitude = input.Latitude!.Value;
        hub.Longitude = input.Longitude!.Value;
        hub.KitchenCapacity = capacity;
        _db.Entry(hub).Property(h => h.KitchenCapacity).IsModified = true;

        // Brands: unlinking only affects new orders; placed orders keep their lines (BR17, UC2 A3).
        var wanted = input.BrandIds.Distinct().ToHashSet();
        hub.HubBrands.RemoveAll(hb => !wanted.Contains(hb.BrandId));
        foreach (var b in wanted.Where(b => hub.HubBrands.All(hb => hb.BrandId != b)))
            hub.HubBrands.Add(new HubBrand { HubId = hub.Id, BrandId = b });

        _audit.Record(actor, nameof(Hub), hub.Id.ToString(), "Update", before, await DescribeAsync(hub));
        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            _db.ChangeTracker.Clear();
            return new ServiceResult { IsConcurrencyConflict = true }.AddError("", ConcurrencyMessage);
        }
        return ServiceResult.Ok();
    }

    // ------------------------------------------------------------------ Delete = deactivate (FR11)
    public Task<int> CountUnfinishedOrdersAsync(int id)
    {
        var unfinished = OrderStatusRules.Unfinished;
        return _db.Orders.CountAsync(o => o.HubId == id && unfinished.Contains(o.Status));
    }

    public async Task<ServiceResult> DeactivateAsync(int id, Actor actor)
    {
        var hub = await _db.Hubs.FirstOrDefaultAsync(h => h.Id == id);
        if (hub is null) return ServiceResult.Fail("", "This hub does not exist or has already been deactivated.");

        var unfinished = await CountUnfinishedOrdersAsync(id);
        if (unfinished > 0)
            return ServiceResult.Fail("", "This hub still has {0} unfinished orders. It can be deactivated once they are Delivered, Cancelled or Failed.", unfinished);

        hub.IsActive = false;
        hub.DeactivatedAt = _clock.Now;
        hub.DeactivatedById = actor.Id;
        _audit.Record(actor, nameof(Hub), hub.Id.ToString(), "Deactivate", new { IsActive = true }, new { IsActive = false });
        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            _db.ChangeTracker.Clear();
            return new ServiceResult { IsConcurrencyConflict = true }.AddError("", ConcurrencyMessage);
        }
        return ServiceResult.Ok();
    }

    // ------------------------------------------------------------------ Validation (UC2 E1)
    private async Task<(ServiceResult Result, int Capacity)> ValidateAsync(HubInput input, int? excludeId)
    {
        var r = new ServiceResult();
        var name = Clean(input.Name);
        if (name.Length == 0) r.AddError(nameof(HubInput.Name), "Enter the hub name.");
        else if (name.Length > 100) r.AddError(nameof(HubInput.Name), "The hub name can have at most 100 characters.");
        else
        {
            // Names stay reserved after a soft delete, so deactivated hubs are included. The SQL Server collation
            // makes the comparison case-insensitive ("pho express hub" = "Pho Express Hub").
            var taken = await _db.Hubs.IgnoreQueryFilters()
                .AnyAsync(h => h.Name == name && (excludeId == null || h.Id != excludeId));
            if (taken) r.AddError(nameof(HubInput.Name), "A hub with this name already exists.");
        }

        if (string.IsNullOrWhiteSpace(input.District) || !HoChiMinhCity.Districts.Contains(input.District))
            r.AddError(nameof(HubInput.District), "Choose a district of Ho Chi Minh City.");

        var street = Clean(input.StreetAddress);
        if (street.Length == 0) r.AddError(nameof(HubInput.StreetAddress), "Enter the street address.");
        else if (street.Length > 200) r.AddError(nameof(HubInput.StreetAddress), "The street address can have at most 200 characters.");

        if (input.Latitude is null || input.Longitude is null)
            r.AddError(nameof(HubInput.Latitude), "Enter the map coordinates (latitude and longitude).");
        else if (!HoChiMinhCity.Contains(input.Latitude.Value, input.Longitude.Value))
            r.AddError(nameof(HubInput.Latitude), "The map pin must be inside Ho Chi Minh City.");

        // A-06: a whole number from 1 to 200. "2.5", "1e2", "abc", "0" and "201" all fail here.
        var capacity = 0;
        var capText = input.KitchenCapacity?.Trim();
        if (string.IsNullOrEmpty(capText)
            || !int.TryParse(capText, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out capacity)
            || capacity < _policy.MinCapacity || capacity > _policy.MaxCapacity)
        {
            r.AddError(nameof(HubInput.KitchenCapacity), "Kitchen capacity must be a whole number from {0} to {1}.",
                       _policy.MinCapacity, _policy.MaxCapacity);
        }

        var brandIds = input.BrandIds.Distinct().ToList();
        if (brandIds.Count == 0) r.AddError(nameof(HubInput.BrandIds), "Choose at least one brand for this hub.");
        else
        {
            var known = await _db.Brands.CountAsync(b => brandIds.Contains(b.Id));
            if (known != brandIds.Count) r.AddError(nameof(HubInput.BrandIds), "One of the chosen brands no longer exists.");
        }
        return (r, capacity);
    }

    private async Task<object> DescribeAsync(Hub hub)
    {
        var ids = hub.HubBrands.Select(b => b.BrandId).ToList();
        var brands = await _db.Brands.IgnoreQueryFilters().Where(b => ids.Contains(b.Id)).OrderBy(b => b.Name).Select(b => b.Name).ToListAsync();
        return new { hub.Name, hub.District, hub.StreetAddress, hub.Latitude, hub.Longitude, hub.KitchenCapacity, Brands = brands };
    }

    private static string Clean(string? s) => string.Join(' ', (s ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries));
}

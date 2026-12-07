using Microsoft.EntityFrameworkCore;
using SaigonBite.Business.Menu;
using SaigonBite.Data.Entities;

namespace SaigonBite.Tests;

/// <summary>UC3 Manage Menu &amp; Brands: deleting a brand (FR17, BR12).</summary>
public class BrandServiceTests
{
    [Fact(DisplayName = "TC-BRAND-01: deleting a brand soft-deletes it and unlinks it from every hub that carried it (FR17, BR12)")]
    public async Task Deleting_a_brand_unlinks_it_from_every_hub()
    {
        await using var t = await (await TestDb.CreateAsync()).WithPeopleAsync();
        var doomed = await t.BrandAsync("Doomed Brand");
        var kept = await t.BrandAsync("Kept Brand");
        var hubA = await t.HubAsync("Hub A", 50, doomed);
        var hubB = await t.HubAsync("Hub B", 50, doomed);
        var hubC = await t.HubAsync("Hub C", 50, kept);

        var service = new BrandService(t.Db, t.Audit(), t.Clock);
        var result = await service.SoftDeleteAsync(doomed.Id, t.AdminActor);

        Assert.True(result.Succeeded);
        var row = await t.Db.Brands.IgnoreQueryFilters().SingleAsync(b => b.Id == doomed.Id);
        Assert.True(row.IsDeleted);                                   // FR17: the row stays for order history
        Assert.Empty(await t.Db.Set<HubBrand>().Where(hb => hb.BrandId == doomed.Id).ToListAsync());
        // Only the deleted brand was unlinked: the other hub keeps its own brand.
        Assert.Single(await t.Db.Set<HubBrand>().Where(hb => hb.HubId == hubC.Id).ToListAsync());
        Assert.Equal(1, await t.Db.AuditLogs.CountAsync(a => a.Entity == "Brand" && a.Action == "Delete"));
    }

    [Fact(DisplayName = "TC-BRAND-02: deleting a brand that does not exist reports NotFound and changes nothing")]
    public async Task Deleting_a_missing_brand_is_not_found()
    {
        await using var t = await (await TestDb.CreateAsync()).WithPeopleAsync();

        var result = await new BrandService(t.Db, t.Audit(), t.Clock).SoftDeleteAsync(9999, t.AdminActor);

        Assert.False(result.Succeeded);
        Assert.Equal(0, await t.Db.AuditLogs.CountAsync());
    }
}

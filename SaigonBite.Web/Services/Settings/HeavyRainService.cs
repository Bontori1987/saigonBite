using Microsoft.EntityFrameworkCore;

namespace SaigonBite.Web.Services.Settings;

public sealed record RainState(bool IsOn, DateTime? ChangedAt, string? ChangedBy);

/// <summary>City-wide heavy-rain flag (BR5, FR12). Duc's pricing engine and the checkout banner read IsOnAsync().
/// The value is snapshotted into each order at placement (FR30, FR36), so switching it off never changes old orders.</summary>
public interface IHeavyRainService
{
    Task<bool> IsOnAsync();
    Task<RainState> GetAsync();
    Task SetAsync(bool on, string adminUserId);
}

public sealed class HeavyRainService(SaigonBiteDbContext db) : IHeavyRainService
{
    private const string Key = "HeavyRain";

    public async Task<bool> IsOnAsync() => (await GetAsync()).IsOn;

    public async Task<RainState> GetAsync()
    {
        var s = await db.Set<SystemSetting>().AsNoTracking().FirstOrDefaultAsync(x => x.Key == Key);
        return s is null ? new RainState(false, null, null) : new RainState(s.Value == "true", s.UpdatedAt, s.UpdatedBy);
    }

    public async Task SetAsync(bool on, string adminUserId)
    {
        var s = await db.Set<SystemSetting>().FirstOrDefaultAsync(x => x.Key == Key);
        if (s is null) { s = new SystemSetting { Key = Key }; db.Set<SystemSetting>().Add(s); }
        s.Value = on ? "true" : "false";
        s.UpdatedAt = DateTime.UtcNow;
        s.UpdatedBy = adminUserId;
        await db.SaveChangesAsync();
    }
}

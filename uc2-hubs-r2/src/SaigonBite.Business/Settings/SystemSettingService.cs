using Microsoft.EntityFrameworkCore;
using SaigonBite.Business.Auditing;
using SaigonBite.Business.Common;
using SaigonBite.Data;
using SaigonBite.Data.Entities;

namespace SaigonBite.Business.Settings;

public sealed record RainFlagState(bool IsOn, string? ChangedBy, DateTime? ChangedAt);

/// <summary>The city-wide heavy-rain flag (FR12, BR5, A-08). Read by checkout and the pricing service (R2 = 10,000).</summary>
public interface ISystemSettingService
{
    Task<RainFlagState> GetHeavyRainAsync();

    /// <summary>Switches the flag. Applies only to orders placed afterwards; placed orders keep their snapshot (BR17).</summary>
    Task<ServiceResult> SetHeavyRainAsync(bool on, Actor actor);
}

public sealed class SystemSettingService : ISystemSettingService
{
    private const string On = "On", Off = "Off";
    private readonly AppDbContext _db;
    private readonly IAuditService _audit;
    private readonly IClock _clock;

    public SystemSettingService(AppDbContext db, IAuditService audit, IClock clock)
    {
        _db = db;
        _audit = audit;
        _clock = clock;
    }

    public async Task<RainFlagState> GetHeavyRainAsync()
    {
        var s = await _db.SystemSettings.AsNoTracking()
            .Where(x => x.Key == SystemSetting.HeavyRainKey)
            .Select(x => new { x.Value, x.ChangedAt, By = x.ChangedBy != null ? x.ChangedBy.FullName : null })
            .FirstOrDefaultAsync();
        return s is null ? new RainFlagState(false, null, null) : new RainFlagState(s.Value == On, s.By, s.ChangedAt);
    }

    public async Task<ServiceResult> SetHeavyRainAsync(bool on, Actor actor)
    {
        if (actor.Role != UserRole.Admin) return ServiceResult.Fail("", "Only a System Admin can change the heavy-rain flag.");

        var row = await _db.SystemSettings.FirstOrDefaultAsync(x => x.Key == SystemSetting.HeavyRainKey);
        var old = row?.Value ?? Off;
        var value = on ? On : Off;
        if (old == value) return ServiceResult.Ok(); // nothing changed, nothing to audit

        if (row is null)
        {
            row = new SystemSetting { Key = SystemSetting.HeavyRainKey };
            _db.SystemSettings.Add(row);
        }
        row.Value = value;
        row.ChangedById = actor.Id;
        row.ChangedAt = _clock.Now;
        _audit.Record(actor, nameof(SystemSetting), SystemSetting.HeavyRainKey, "Update", old, value);
        await _db.SaveChangesAsync();
        return ServiceResult.Ok();
    }
}

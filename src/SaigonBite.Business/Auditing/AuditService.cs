using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SaigonBite.Business.Common;
using SaigonBite.Data;
using SaigonBite.Data.Entities;

namespace SaigonBite.Business.Auditing;

public sealed record AuditEntry(long Id, DateTime At, string ActorName, string ActorRole, string Entity, string EntityId,
                                string Action, string? OldValue, string? NewValue, string? Reason);

public interface IAuditService
{
    /// <summary>
    /// Stages one audit row in the caller's unit of work, so it is saved in the same transaction as the change
    /// and is not written if the change fails (UC2 E5, NFR7).
    /// </summary>
    void Record(Actor actor, string entity, string entityId, string action, object? oldValue, object? newValue, string? reason = null);

    Task<IReadOnlyList<AuditEntry>> ListAsync(string? entity = null, string? entityId = null, int take = 200);
}

/// <summary>Append-only audit trail (NFR7). This class only inserts and reads; nothing updates or deletes a row.</summary>
public sealed class AuditService : IAuditService
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };
    private readonly AppDbContext _db;
    private readonly IClock _clock;

    public AuditService(AppDbContext db, IClock clock) { _db = db; _clock = clock; }

    public void Record(Actor actor, string entity, string entityId, string action, object? oldValue, object? newValue, string? reason = null)
    {
        _db.AuditLogs.Add(new AuditLog
        {
            ActorId = actor.Id,
            ActorRole = actor.Role.ToString(),
            At = _clock.Now,
            Entity = entity,
            EntityId = entityId,
            Action = action,
            OldValue = Serialize(oldValue),
            NewValue = Serialize(newValue),
            Reason = reason
        });
    }

    public async Task<IReadOnlyList<AuditEntry>> ListAsync(string? entity = null, string? entityId = null, int take = 200)
    {
        var q = _db.AuditLogs.AsNoTracking().AsQueryable();
        if (!string.IsNullOrEmpty(entity)) q = q.Where(a => a.Entity == entity);
        if (!string.IsNullOrEmpty(entityId)) q = q.Where(a => a.EntityId == entityId);
        return await q.OrderByDescending(a => a.Id).Take(take)
            .Select(a => new AuditEntry(a.Id, a.At, a.Actor != null ? a.Actor.FullName : "system", a.ActorRole, a.Entity,
                                        a.EntityId, a.Action, a.OldValue, a.NewValue, a.Reason))
            .ToListAsync();
    }

    private static string? Serialize(object? value) => value switch
    {
        null => null,
        string s => s,
        _ => JsonSerializer.Serialize(value, Json)
    };
}

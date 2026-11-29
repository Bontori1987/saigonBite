namespace SaigonBite.Data.Entities;

/// <summary>Key/value settings. Key "HeavyRain" holds the city-wide rain flag (FR12, A-08).</summary>
public class SystemSetting
{
    public const string HeavyRainKey = "HeavyRain";

    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
    public int? ChangedById { get; set; }
    public User? ChangedBy { get; set; }
    public DateTime ChangedAt { get; set; }
}

/// <summary>Append-only audit trail (NFR7). No code path updates or deletes a row.</summary>
public class AuditLog
{
    public long Id { get; set; }
    public int? ActorId { get; set; }
    public User? Actor { get; set; }
    public string ActorRole { get; set; } = "";
    public DateTime At { get; set; }
    public string Entity { get; set; } = "";
    public string EntityId { get; set; } = "";
    public string Action { get; set; } = "";
    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
    public string? Reason { get; set; }
}

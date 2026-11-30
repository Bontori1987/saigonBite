namespace SaigonBite.Domain.Entities;

/// <summary>Key/value setting that records who changed it and when (FR12 heavy-rain flag, NFR7 audit).</summary>
public class SystemSetting
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string? UpdatedBy { get; set; }
}

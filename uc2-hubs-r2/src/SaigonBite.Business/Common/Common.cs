using SaigonBite.Data.Entities;

namespace SaigonBite.Business.Common;

/// <summary>Who is calling a service. Controllers build it from the signed-in user; services never read HTTP.</summary>
public sealed record Actor(int Id, UserRole Role);

/// <summary>One validation or business error. Message is an English key that the presentation layer localizes (EN / VI).</summary>
public sealed record ServiceError(string Field, string Message, params object[] Args);

public class ServiceResult
{
    public List<ServiceError> Errors { get; } = new();
    public bool Succeeded => Errors.Count == 0;

    /// <summary>True when the save lost an optimistic-concurrency race (NFR5).</summary>
    public bool IsConcurrencyConflict { get; init; }

    public ServiceResult AddError(string field, string message, params object[] args)
    {
        Errors.Add(new ServiceError(field, message, args));
        return this;
    }

    public static ServiceResult Ok() => new();
    public static ServiceResult Fail(string field, string message, params object[] args) => new ServiceResult().AddError(field, message, args);
}

public class ServiceResult<T> : ServiceResult
{
    public T? Value { get; init; }

    public static ServiceResult<T> Ok(T value) => new() { Value = value };
    public static ServiceResult<T> From(ServiceResult failed)
    {
        var r = new ServiceResult<T> { IsConcurrencyConflict = failed.IsConcurrencyConflict };
        r.Errors.AddRange(failed.Errors);
        return r;
    }
}

/// <summary>All time rules use Vietnam time, UTC+7 (A-14, NFR6d). Tests inject a fixed clock.</summary>
public interface IClock
{
    DateTime Now { get; }
    DateOnly Today => DateOnly.FromDateTime(Now);
}

public sealed class VietnamClock : IClock
{
    private static readonly TimeZoneInfo Zone = FindZone();

    public DateTime Now => DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Zone), DateTimeKind.Unspecified);

    private static TimeZoneInfo FindZone()
    {
        foreach (var id in new[] { "Asia/Ho_Chi_Minh", "SE Asia Standard Time" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (TimeZoneNotFoundException) { }
        }
        return TimeZoneInfo.CreateCustomTimeZone("UTC+7", TimeSpan.FromHours(7), "UTC+7", "UTC+7");
    }
}

public sealed class FixedClock : IClock
{
    public FixedClock(DateTime now) => Now = now;
    public DateTime Now { get; set; }
}

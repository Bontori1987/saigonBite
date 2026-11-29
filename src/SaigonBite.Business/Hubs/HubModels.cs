namespace SaigonBite.Business.Hubs;

/// <summary>What the Admin typed into the hub form (FR8, FR10). Capacity is kept as typed so the business layer
/// can reject 2.5 or "abc" with the same message as 0 or 201 (A-06).</summary>
public sealed class HubInput
{
    public string? Name { get; set; }
    public string? District { get; set; }
    public string? StreetAddress { get; set; }
    public decimal? Latitude { get; set; }
    public decimal? Longitude { get; set; }
    public string? KitchenCapacity { get; set; }
    public List<int> BrandIds { get; set; } = new();

    /// <summary>Base64 RowVersion read with the form, for optimistic concurrency (NFR5).</summary>
    public string? RowVersion { get; set; }
}

public enum HubListFilter { Active, Deactivated }

public sealed record HubListItem(int Id, string Name, string District, string StreetAddress, int Capacity,
                                 bool IsActive, DateTime? DeactivatedAt, IReadOnlyList<string> Brands, HubLoad Load);

public sealed record HubListPage(IReadOnlyList<HubListItem> Items, int ActiveCount, int DeactivatedCount);

public sealed record BrandOption(int Id, string Name);

public sealed record HubDetail(int Id, string Name, string District, string StreetAddress, decimal Latitude, decimal Longitude,
                               int Capacity, bool IsActive, DateTime? DeactivatedAt, string? DeactivatedBy,
                               IReadOnlyList<string> Brands, HubLoad Load, int UnfinishedOrders,
                               IReadOnlyDictionary<string, int> UnfinishedByStatus, string RowVersion);

/// <summary>Ho Chi Minh City reference data used to validate a hub's location (UC2 E1).</summary>
public static class HoChiMinhCity
{
    public static readonly IReadOnlyList<string> Districts = new[]
    {
        "District 1", "District 3", "District 4", "District 5", "District 6", "District 7", "District 8", "District 10",
        "District 11", "District 12", "Binh Thanh", "Phu Nhuan", "Tan Binh", "Tan Phu", "Go Vap", "Binh Tan", "Thu Duc",
        "Nha Be", "Binh Chanh", "Hoc Mon", "Cu Chi", "Can Gio"
    };

    // Bounding box of the city's administrative area.
    public const decimal MinLatitude = 10.37m, MaxLatitude = 11.16m;
    public const decimal MinLongitude = 106.35m, MaxLongitude = 107.03m;

    public static bool Contains(decimal lat, decimal lng) =>
        lat >= MinLatitude && lat <= MaxLatitude && lng >= MinLongitude && lng <= MaxLongitude;
}

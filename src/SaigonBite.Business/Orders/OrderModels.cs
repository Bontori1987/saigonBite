// ---------------------------------------------------------------------------
// Version  : 1.0  (29 Nov 2026, M1 (Hua Thuc Nhi))
// Created  : Input and output shapes for UC1 Place and Manage Orders
//            (FR21-FR39). Controllers and views see only these records, never
//            an EF entity, which is what keeps the presentation layer off the
//            persistence model (section 2.5).
// ---------------------------------------------------------------------------

using SaigonBite.Business.Hubs;
using SaigonBite.Domain.Orders;
using SaigonBite.Domain.Pricing;

namespace SaigonBite.Business.Orders;

/// <summary>A delivery address the signed-in customer can order to (FR21).</summary>
public sealed record AddressOption(int Id, string Label, string Display);

/// <summary>
/// A hub offered for one address (FR21, FR22).
/// <paramref name="DistanceKm"/> is the Haversine distance rounded to 0.01 km (A-05); BR2 refuses
/// anything above 8 km, and BR8 refuses a hub whose load badge is Full.
/// </summary>
public sealed record HubOption(
    int Id, string Name, string District, decimal DistanceKm, HubLoad Load)
{
    public bool WithinCoverage => DistanceKm <= PricingPolicy.MaxDistanceKm;   // BR2
    public bool CanTakeOrders  => WithinCoverage && Load.AcceptsNewOrders;      // BR2 + BR8
}

/// <summary>One item on a hub's menu (FR23). Deleted items never reach this list.</summary>
public sealed record MenuItemOption(
    int Id, string BrandName, string Name, string Category, decimal Price, string? ImageUrl, bool IsAvailable);

/// <summary>One line the customer put in the cart. Quantity is validated by BR12 in the engine.</summary>
public sealed record CartLine(int MenuItemId, int Quantity);

/// <summary>Everything the customer has chosen, before anything is written (FR23 to FR35).</summary>
public sealed class OrderDraft
{
    public int HubId { get; set; }
    public int AddressId { get; set; }
    public List<CartLine> Lines { get; set; } = new();
    public string? VoucherCode { get; set; }
    public PaymentMethod PaymentMethod { get; set; } = PaymentMethod.MoMo;
}

/// <summary>One priced cart line, for the checkout table (FR25).</summary>
public sealed record QuotedLine(int MenuItemId, string Name, decimal UnitPrice, int Quantity, decimal LineTotal);

/// <summary>
/// The nine-step breakdown shown before the customer commits (FR25 to FR32), plus everything the
/// checkout page needs to explain itself: why a voucher was ignored, which methods BR13 allows.
/// </summary>
public sealed record OrderQuote(
    IReadOnlyList<QuotedLine> Lines,
    PriceBreakdown Breakdown,
    HubOption Hub,
    decimal DistanceKm,
    bool IsHeavyRain,
    bool QuietDiscountApplies,
    string? VoucherCode,
    string? VoucherIgnoredReason,
    IReadOnlyList<PaymentMethod> AllowedPaymentMethods);

/// <summary>A row of "my orders" (FR37).</summary>
public sealed record OrderListItem(
    int Id, string Code, DateTime PlacedAt, string HubName, OrderStatus Status,
    decimal RoundedTotal, PaymentMethod PaymentMethod, int LineCount);

/// <summary>One status change, for the tracking timeline (FR37, FR47).</summary>
public sealed record OrderTimelineEntry(OrderStatus? From, OrderStatus To, string Actor, DateTime At, string? Reason);

/// <summary>
/// The whole order as the customer sees it (FR37). The breakdown is read back from PRICE_SNAPSHOT,
/// never recalculated, so what is shown is what was charged (BR17, FR36).
/// </summary>
public sealed record OrderDetailView(
    int Id,
    string Code,
    DateTime PlacedAt,
    int HubId,
    string HubName,
    string DeliveryAddress,
    OrderStatus Status,
    PaymentMethod PaymentMethod,
    bool IsCashCollected,
    string? CancelReason,
    IReadOnlyList<QuotedLine> Lines,
    PriceBreakdown Breakdown,
    decimal DistanceKm,
    bool IsHeavyRain,
    string? VoucherCode,
    IReadOnlyList<OrderTimelineEntry> Timeline)
{
    /// <summary>FR38: items may be changed only while the order is still Placed.</summary>
    public bool CanEdit => Status == OrderStatus.Placed;

    /// <summary>FR39: the customer may cancel from Placed or Confirmed; the state machine is the authority.</summary>
    public bool CanCancel => Status is OrderStatus.Placed or OrderStatus.Confirmed;
}

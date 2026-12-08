// ---------------------------------------------------------------------------
// Version  : 1.0  (29 Nov 2026, M1 (Hua Thuc Nhi))
// Created  : Presentation-layer helpers for UC1 Place and Manage Orders.
//            The cart is a browser-session value, not a database table: it is
//            not a business concept and nothing in SaigonBite.Business knows it
//            exists. The business layer only ever receives a finished OrderDraft
//            (FR23, FR25), which is what keeps the cart out of the domain model.
// ---------------------------------------------------------------------------

using System.Text.Json;
using SaigonBite.Business.Orders;
using SaigonBite.Domain.Orders;
using SaigonBite.Domain.Pricing;

namespace SaigonBite.Web.Infrastructure;

/// <summary>
/// What the customer has chosen so far, kept in Session between requests (FR21, FR22, FR23).
/// Quantities are a map so adding the same item twice adds up instead of making a second line.
/// </summary>
public sealed class CartState
{
    public int? AddressId { get; set; }
    public int? HubId { get; set; }
    public Dictionary<int, int> Items { get; set; } = new();
    public string? VoucherCode { get; set; }
    public PaymentMethod? PaymentMethod { get; set; }

    public bool IsEmpty => Items.Count == 0;
    public int TotalQuantity => Items.Values.Sum();

    /// <summary>
    /// The hub decides which menu the items came from, so changing the hub must empty the cart:
    /// a dish from Pho Express cannot be cooked by a kitchen that does not operate that brand (FR23).
    /// </summary>
    public void SwitchHub(int hubId)
    {
        if (HubId == hubId) return;
        HubId = hubId;
        Items.Clear();
    }

    public void Add(int menuItemId, int quantity)
    {
        var current = Items.GetValueOrDefault(menuItemId);
        Set(menuItemId, current + quantity);
    }

    /// <summary>BR12 bounds are enforced by the engine; clamping here only keeps the form honest.</summary>
    public void Set(int menuItemId, int quantity)
    {
        if (quantity <= 0) { Items.Remove(menuItemId); return; }
        Items[menuItemId] = Math.Min(quantity, PricingPolicy.MaxQuantityPerLine);
    }

    public IReadOnlyList<CartLine> ToLines() =>
        Items.Select(kv => new CartLine(kv.Key, kv.Value)).ToList();

    public OrderDraft ToDraft() => new()
    {
        AddressId = AddressId ?? 0,
        HubId = HubId ?? 0,
        Lines = ToLines().ToList(),
        VoucherCode = VoucherCode,
        PaymentMethod = PaymentMethod ?? Domain.Pricing.PaymentMethod.MoMo
    };
}

public static class CartSession
{
    private const string Key = "sb:cart";

    public static CartState Cart(this ISession session)
    {
        var json = session.GetString(Key);
        if (string.IsNullOrEmpty(json)) return new CartState();
        return JsonSerializer.Deserialize<CartState>(json) ?? new CartState();
    }

    public static void SaveCart(this ISession session, CartState cart) =>
        session.SetString(Key, JsonSerializer.Serialize(cart));

    public static void ClearCart(this ISession session) => session.Remove(Key);
}

/// <summary>Formatting and labels for the UC1 views. Display only: no rule is decided here.</summary>
public static class OrderDisplay
{
    /// <summary>
    /// VND has no minor unit and every total is already a whole thousand after BR11, so the amount
    /// is shown as a grouped integer. Both cultures share en-US number formatting (see Program.cs),
    /// so "123,000 ₫" reads the same in EN and VI.
    /// </summary>
    public static string Vnd(decimal amount) => amount.ToString("N0") + " ₫";

    /// <summary>Signed, for the discount rows of the checkout breakdown (FR26, FR27).</summary>
    public static string Minus(decimal amount) => amount == 0 ? Vnd(0) : "− " + Vnd(amount);

    public static string Plus(decimal amount) => amount == 0 ? Vnd(0) : "+ " + Vnd(amount);

    /// <summary>English label, used as the localization key for the EN / VI resource file (NFR3).</summary>
    public static string PaymentLabel(PaymentMethod method) => method switch
    {
        PaymentMethod.MoMo => "MoMo wallet",
        PaymentMethod.VNPay => "VNPay",
        PaymentMethod.ApplePay => "Apple Pay",
        PaymentMethod.PayPal => "PayPal",
        PaymentMethod.CashOnDelivery => "Cash on delivery",
        PaymentMethod.ZaloPay => "ZaloPay",
        _ => method.ToString()
    };

    public static string PaymentHint(PaymentMethod method) => method switch
    {
        PaymentMethod.MoMo => "Vietnamese e-wallet. Local customers only (BR13).",
        PaymentMethod.VNPay => "Vietnamese bank gateway. Local customers only (BR13).",
        PaymentMethod.ApplePay => "For foreign tourists (BR13).",
        PaymentMethod.PayPal => "For foreign tourists (BR13).",
        PaymentMethod.CashOnDelivery => "Pay the shipper in cash. Limited to 1,000,000 VND (BR14).",
        PaymentMethod.ZaloPay => "Vietnamese e-wallet. Local customers only (BR13).",
        _ => ""
    };

    public static string StatusLabel(OrderStatus status) =>
        status == OrderStatus.OutForDelivery ? "Out for delivery" : status.ToString();

    /// <summary>Maps a lifecycle state onto the badge colours the design system already defines.</summary>
    public static string StatusCss(OrderStatus status) => status switch
    {
        OrderStatus.Ready or OrderStatus.Delivered => "quiet",
        OrderStatus.Cancelled or OrderStatus.Failed => "full",
        _ => "normal"
    };
}

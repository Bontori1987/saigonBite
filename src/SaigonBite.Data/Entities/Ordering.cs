namespace SaigonBite.Data.Entities;

/// <summary>An order. UC1 (owner 523C0021); lifecycle UC6 (owner 523K0043). Never deleted.</summary>
public class Order
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public int? ShipperId { get; set; }
    public StaffUser? Shipper { get; set; }
    public int HubId { get; set; }
    public Hub? Hub { get; set; }
    public int AddressId { get; set; }
    public Address? Address { get; set; }
    public int? VoucherId { get; set; }
    public Voucher? Voucher { get; set; }
    public OrderStatus Status { get; set; }
    public PaymentMethod PaymentMethod { get; set; }

    /// <summary>Vietnam time, UTC+7 (A-14).</summary>
    public DateTime PlacedAt { get; set; }

    /// <summary>Rounded total (BR11). Money is decimal(18,2) everywhere (NFR6a).</summary>
    public decimal RoundedTotal { get; set; }

    /// <summary>COD only: the shipper confirmed the cash was collected. The state machine reads it before Delivered (BR14, FR44).</summary>
    public bool IsCashCollected { get; set; }
    public string? CancelReason { get; set; }
    public string? DeliveryNote { get; set; }
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();

    public List<OrderLine> Lines { get; set; } = new();
    public PriceSnapshot? Snapshot { get; set; }
    public List<Payment> Payments { get; set; } = new();
    public List<OrderStatusHistory> History { get; set; } = new();
}

public class OrderLine
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public Order? Order { get; set; }
    public int MenuItemId { get; set; }
    public MenuItem? MenuItem { get; set; }

    /// <summary>Menu price copied at placement (BR17).</summary>
    public decimal UnitPrice { get; set; }

    /// <summary>1 to 20 (BR12). CHECK constraint in the database.</summary>
    public int Quantity { get; set; }
}

/// <summary>One row per order, stored at placement and never recalculated (FR36, BR17).</summary>
public class PriceSnapshot
{
    public int OrderId { get; set; }
    public Order? Order { get; set; }
    public DateTime PlacedAt { get; set; }
    /// <summary>Orders in Confirmed or Preparing at placement, not counting this one (A-06). Two integers, not a percentage,
    /// so the load rule can be re-evaluated exactly when an order is re-priced (BR17, NFR6c).</summary>
    public int ActiveOrdersAtHub { get; set; }

    /// <summary>Kitchen capacity of the hub at placement, 1 to 200. Stored because the Admin can change the hub later (UC2).</summary>
    public int HubCapacity { get; set; }
    public bool IsHeavyRain { get; set; }
    public decimal DistanceKm { get; set; }

    /// <summary>S: item subtotal.</summary>
    public decimal Subtotal { get; set; }

    /// <summary>Q: Quiet Kitchen discount (BR7). Report R2 counts orders with Q &gt; 0.</summary>
    public decimal QuietDiscount { get; set; }

    /// <summary>V: voucher discount (BR9).</summary>
    public decimal VoucherDiscount { get; set; }

    /// <summary>
    /// BR17: the voucher's terms exactly as they stood when the order was placed. Null when no
    /// voucher was applied.
    ///
    /// Storing the computed V alone is not enough. Editing the items (FR38) changes S, so V has to be
    /// worked out again — and reading the VOUCHER row at that moment would price the order on terms it
    /// never agreed to, because UC4 lets an admin edit or delete a voucher afterwards. These four are
    /// everything PricingEngine needs for step (3): the type and its value, the cap a PERCENT is
    /// clamped to, and the minimum subtotal that decides whether it applies at all.
    /// </summary>
    public VoucherType? VoucherType { get; set; }
    public decimal? VoucherValue { get; set; }
    public decimal? VoucherMaxDiscount { get; set; }
    public decimal? VoucherMinSubtotal { get; set; }

    /// <summary>F = S - Q - V.</summary>
    public decimal FoodTotal { get; set; }

    /// <summary>D: delivery fee (BR3, BR6).</summary>
    public decimal DeliveryFee { get; set; }

    /// <summary>R: rush-hour surcharge (BR4).</summary>
    public decimal RushSurcharge { get; set; }

    /// <summary>R2: heavy-rain surcharge (BR5).</summary>
    public decimal RainSurcharge { get; set; }
    public decimal RawTotal { get; set; }
    public decimal RoundedTotal { get; set; }
}

public class Payment
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public Order? Order { get; set; }
    public PaymentMethod Method { get; set; }
    public PaymentKind Kind { get; set; }
    public decimal Amount { get; set; }
    public PaymentStatus Status { get; set; }
    public string? GatewayRef { get; set; }
    public DateTime CreatedAt { get; set; }
}

/// <summary>Exactly one row per status change (FR47). R2 reads the Confirmed and Ready rows.</summary>
public class OrderStatusHistory
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public Order? Order { get; set; }
    public OrderStatus? FromStatus { get; set; }
    public OrderStatus ToStatus { get; set; }
    public int ActorId { get; set; }
    public User? Actor { get; set; }
    public DateTime At { get; set; }
    public string? Reason { get; set; }
}

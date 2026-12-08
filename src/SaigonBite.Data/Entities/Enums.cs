namespace SaigonBite.Data.Entities;

/// <summary>Role column of USERS (NFR4 role-based access).</summary>
public enum UserRole { Customer, KitchenStaff, Shipper, Admin }

/// <summary>CustomerType column of USERS (BR13, BR18).</summary>
public enum CustomerType { Local, Tourist }

/// <summary>The eight order states of the lifecycle (BR15, spec section C).</summary>
public enum OrderStatus { Placed, Confirmed, Preparing, Ready, OutForDelivery, Delivered, Cancelled, Failed }

public enum PaymentMethod { MoMo, VNPay, ApplePay, PayPal, COD, ZaloPay }

public enum PaymentKind { Charge, Refund }

public enum PaymentStatus { Pending, Paid, Refunded, Declined }

public enum VoucherType { Percent, Fixed }

public enum VerificationChannel { Sms, Email }

public static class OrderStatusRules
{
    /// <summary>States that count toward a hub's load (BR8, FR9). Placed is not counted (A-07).</summary>
    public static readonly OrderStatus[] LoadStates = { OrderStatus.Confirmed, OrderStatus.Preparing };

    /// <summary>States an order can still leave. A hub with any order in one of these cannot be deactivated (FR11).</summary>
    public static readonly OrderStatus[] Unfinished =
    {
        OrderStatus.Placed, OrderStatus.Confirmed, OrderStatus.Preparing, OrderStatus.Ready, OrderStatus.OutForDelivery
    };
}

// ---------------------------------------------------------------------------
// Version  : 2.0  (29 Nov 2026, M1 (Hua Thuc Nhi))
// Changed  : Moved from SaigonBite.Web to the business layer and rewired to
//            M2's AppDbContext and SaigonBite.Data.Entities. Domain enums are
//            converted through PaymentMapping, never assigned across. The
//            refund path now reads the customer type from ORDERS -> USERS
//            instead of a denormalised column, because the merged schema keeps
//            it on the customer.
// Previous : 1.1 (29 Nov 2026, M1), itself merged from M3's 1.0
// ---------------------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using SaigonBite.Data;
using SaigonBite.Domain.Payments;
using SaigonBite.Domain.Pricing;
using DataEntities = SaigonBite.Data.Entities;

namespace SaigonBite.Business.Payments;

/// <summary>
/// The application-layer face of the payment module - FR35, FR39, FR44, FR45, BR13, BR14.
///
/// Controllers depend on this interface and never on AppDbContext, which is the rule
/// DependencyInjection.AddSaigonBite states for every service in this layer.
/// </summary>
public interface IPaymentService
{
    IReadOnlyList<PaymentMethod> MethodsFor(CustomerType customerType);
    Task<PaymentResult> PayAsync(PaymentRequest request, PaymentMethod method);
    Task<RefundResult> RefundFullAsync(int orderId);                       // BR16: Cancelled / Failed -> full refund
    Task<PaymentResult> ConfirmCashAsync(int orderId, decimal collected);  // FR44: shipper confirms COD cash
}

public sealed class PaymentService(PaymentStrategyResolver resolver, AppDbContext db) : IPaymentService
{
    public IReadOnlyList<PaymentMethod> MethodsFor(CustomerType customerType) =>
        resolver.MethodsFor(customerType);

    public async Task<PaymentResult> PayAsync(PaymentRequest request, PaymentMethod method)
    {
        IPaymentStrategy strategy;
        try
        {
            strategy = resolver.Resolve(method, request.CustomerType);              // BR13
        }
        catch (InvalidPaymentMethodException)
        {
            return PaymentResult.Declined("Err.PaymentMethodNotAllowed");
        }

        var result = strategy.Charge(request);                                      // BR14 lives inside CodPayment

        db.Payments.Add(new DataEntities.Payment
        {
            OrderId    = request.OrderId,
            Method     = method.ToData(),
            Kind       = PaymentKind.Charge.ToData(),
            Amount     = request.Amount,
            Status     = result.Status.ToData(),
            GatewayRef = result.Reference,
            CreatedAt  = DateTime.Now                                               // A-14: server time
        });

        await db.SaveChangesAsync();
        return result;
    }

    public async Task<RefundResult> RefundFullAsync(int orderId)
    {
        // The customer type decides which strategy may refund (BR13), and it lives on USERS in
        // the merged schema, so the customer is loaded with the order rather than guessed from
        // the payment method.
        var order = await db.Orders
            .Include(o => o.Customer)
            .FirstOrDefaultAsync(o => o.Id == orderId);

        if (order is null)          return RefundResult.Failed("Err.OrderNotFound");
        if (order.Customer is null) return RefundResult.Failed("Err.OrderHasNoCustomer");

        var charge = await db.Payments
            .Where(p => p.OrderId == orderId
                     && p.Kind == DataEntities.PaymentKind.Charge
                     && p.Status == DataEntities.PaymentStatus.Paid)
            .OrderByDescending(p => p.Id)
            .FirstOrDefaultAsync();

        if (charge is null) return RefundResult.NothingToRefund();                  // COD, or never paid

        // Already refunded? Then there is nothing left to give back.
        var alreadyRefunded = await db.Payments
            .AnyAsync(p => p.OrderId == orderId && p.Kind == DataEntities.PaymentKind.Refund);
        if (alreadyRefunded) return RefundResult.NothingToRefund();

        var strategy = resolver.Resolve(charge.Method.ToDomain(), order.Customer.CustomerType.ToDomain());
        var refund = strategy.Refund(charge.GatewayRef, charge.Amount);

        if (!refund.Success) return refund;

        // Append rather than overwrite: the charge row stays, so R1 can still see what was
        // taken and the audit trail keeps both halves of the story (NFR7, FR49).
        db.Payments.Add(new DataEntities.Payment
        {
            OrderId    = orderId,
            Method     = charge.Method,
            Kind       = PaymentKind.Refund.ToData(),
            Amount     = refund.Amount,
            Status     = PaymentStatus.Refunded.ToData(),
            GatewayRef = refund.Reference,
            CreatedAt  = DateTime.Now
        });

        await db.SaveChangesAsync();
        return refund;
    }

    public async Task<PaymentResult> ConfirmCashAsync(int orderId, decimal collected)
    {
        var charge = await db.Payments
            .Where(p => p.OrderId == orderId
                     && p.Kind == DataEntities.PaymentKind.Charge
                     && p.Method == DataEntities.PaymentMethod.COD)
            .OrderByDescending(p => p.Id)
            .FirstOrDefaultAsync();

        if (charge is null) return PaymentResult.Declined("Err.NotCodOrder");
        if (charge.Status == DataEntities.PaymentStatus.Paid)
            return PaymentResult.Paid(charge.GatewayRef ?? "COD");

        // BR14, FR44: the cash handed over must equal the rounded total exactly.
        if (collected != charge.Amount) return PaymentResult.Declined("Err.CashMismatch");

        charge.Status = PaymentStatus.Paid.ToData();
        charge.GatewayRef = $"COD-{orderId}";

        // Let the state machine's BR14 guard pass: OutForDelivery -> Delivered needs this flag.
        var order = await db.Orders.FirstOrDefaultAsync(o => o.Id == orderId);
        if (order is not null) order.IsCashCollected = true;

        await db.SaveChangesAsync();
        return PaymentResult.Paid(charge.GatewayRef);
    }
}

// ---------------------------------------------------------------------------
// Version  : 1.1  (29 Nov 2026, M1 (Hua Thuc Nhi))
// Changed  : Takes SaigonBiteDbContext, writes Orders.Payment, appends a refund row instead of overwriting the charge, reads CustomerType from the order.
// Previous : 1.0 (29 Nov 2026, M3)
// ---------------------------------------------------------------------------
using Microsoft.EntityFrameworkCore;
using SaigonBite.Domain.Orders;
using SaigonBite.Domain.Payments;
using SaigonBite.Domain.Pricing;
using SaigonBite.Web.Data;

namespace SaigonBite.Web.Payments;

/// <summary>
/// The application-layer face of the payment module â€” FR35, FR39, FR44, FR45, BR13, BR14.
///
/// MERGED from M3's version. Four changes, each noted at its line:
///  1. takes SaigonBiteDbContext rather than the base DbContext, so DI can resolve it;
///  2. writes SaigonBite.Domain.Orders.Payment, the entity the DbContext and the migration map;
///  3. a refund APPENDS a row instead of overwriting the charge (NFR7, FR49);
///  4. the refund path reads CustomerType from the order instead of guessing it from the method.
/// </summary>
public interface IPaymentService
{
    IReadOnlyList<PaymentMethod> MethodsFor(CustomerType customerType);
    Task<PaymentResult> PayAsync(PaymentRequest request, PaymentMethod method);
    Task<RefundResult> RefundFullAsync(int orderId);                       // BR16: Cancelled / Failed -> full refund
    Task<PaymentResult> ConfirmCashAsync(int orderId, decimal collected);  // FR44: shipper confirms COD cash
}

public sealed class PaymentService(PaymentStrategyResolver resolver, SaigonBiteDbContext db) : IPaymentService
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

        db.Payments.Add(new Payment
        {
            OrderId    = request.OrderId,
            Method     = method,
            Kind       = PaymentKind.Charge,
            Amount     = request.Amount,
            Status     = result.Status,
            GatewayRef = result.Reference,
            CreatedAt  = DateTime.Now
        });

        await db.SaveChangesAsync();
        return result;
    }

    public async Task<RefundResult> RefundFullAsync(int orderId)
    {
        // The customer type is on the order, so the strategy is resolved from fact rather than
        // inferred from the payment method.
        var order = await db.Orders.FirstOrDefaultAsync(o => o.Id == orderId);
        if (order is null) return RefundResult.Failed("Err.OrderNotFound");

        var charge = await db.Payments
            .Where(p => p.OrderId == orderId
                     && p.Kind == PaymentKind.Charge
                     && p.Status == PaymentStatus.Paid)
            .OrderByDescending(p => p.Id)
            .FirstOrDefaultAsync();

        if (charge is null) return RefundResult.NothingToRefund();                  // COD, or never paid

        // Already refunded? Then there is nothing left to give back.
        var alreadyRefunded = await db.Payments
            .AnyAsync(p => p.OrderId == orderId && p.Kind == PaymentKind.Refund);
        if (alreadyRefunded) return RefundResult.NothingToRefund();

        var strategy = resolver.Resolve(charge.Method, order.CustomerType);
        var refund = strategy.Refund(charge.GatewayRef, charge.Amount);

        if (!refund.Success) return refund;

        // Append rather than overwrite: the charge row stays, so R1 can still see what was
        // taken and the audit trail keeps both halves of the story.
        db.Payments.Add(new Payment
        {
            OrderId    = orderId,
            Method     = charge.Method,
            Kind       = PaymentKind.Refund,
            Amount     = refund.Amount,
            Status     = PaymentStatus.Refunded,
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
                     && p.Kind == PaymentKind.Charge
                     && p.Method == PaymentMethod.CashOnDelivery)
            .OrderByDescending(p => p.Id)
            .FirstOrDefaultAsync();

        if (charge is null) return PaymentResult.Declined("Err.NotCodOrder");
        if (charge.Status == PaymentStatus.Paid) return PaymentResult.Paid(charge.GatewayRef ?? "COD");

        // BR14, FR44: the cash handed over must equal the rounded total exactly.
        if (collected != charge.Amount) return PaymentResult.Declined("Err.CashMismatch");

        charge.Status = PaymentStatus.Paid;
        charge.GatewayRef = $"COD-{orderId}";

        // Let the state machine's BR14 guard pass: OutForDelivery -> Delivered needs this flag.
        var order = await db.Orders.FirstOrDefaultAsync(o => o.Id == orderId);
        if (order is not null) order.IsCashCollected = true;

        await db.SaveChangesAsync();
        return PaymentResult.Paid(charge.GatewayRef);
    }
}

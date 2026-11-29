using Microsoft.EntityFrameworkCore;
using SaigonBite.Domain.Entities;
using SaigonBite.Domain.Payments;

namespace SaigonBite.Web.Payments;

// Needs a Payment table (entity: SaigonBite.Domain/Entities/Payment.cs). Merge AFTER Duc's schema, then register with
// services.AddScoped<IPaymentService, PaymentService>();

public interface IPaymentService
{
    IReadOnlyList<PaymentMethod> MethodsFor(CustomerType customerType);
    Task<PaymentResult> PayAsync(PaymentRequest request, PaymentMethod method);
    Task<RefundResult> RefundFullAsync(int orderId);                       // BR16: Cancelled / Failed -> full refund
    Task<PaymentResult> ConfirmCashAsync(int orderId, decimal collected);  // FR44: shipper confirms COD cash
}

public sealed class PaymentService(PaymentStrategyResolver resolver, DbContext db) : IPaymentService
{
    public IReadOnlyList<PaymentMethod> MethodsFor(CustomerType customerType) => resolver.MethodsFor(customerType);

    public async Task<PaymentResult> PayAsync(PaymentRequest request, PaymentMethod method)
    {
        IPaymentStrategy strategy;
        try { strategy = resolver.Resolve(method, request.CustomerType); }          // BR13
        catch (InvalidPaymentMethodException) { return PaymentResult.Declined("Err.PaymentMethodNotAllowed"); }

        var result = strategy.Charge(request);                                       // BR14 is checked inside CodPayment

        db.Set<Payment>().Add(new Payment
        {
            OrderId = request.OrderId, Method = method, Amount = request.Amount,
            Status = result.Status, Reference = result.Reference
        });
        await db.SaveChangesAsync();
        return result;
    }

    public async Task<RefundResult> RefundFullAsync(int orderId)
    {
        var payment = await db.Set<Payment>().Where(p => p.OrderId == orderId && p.Status == PaymentStatus.Paid)
                                       .OrderByDescending(p => p.Id).FirstOrDefaultAsync();
        if (payment is null) return RefundResult.NothingToRefund();                 // COD, or never paid

        // Customer type is irrelevant for a refund, so look the strategy up by method only.
        var strategy = resolver.Resolve(payment.Method, payment.Method is PaymentMethod.ApplePay or PaymentMethod.PayPal
                                                          ? CustomerType.Tourist : CustomerType.Local);
        var refund = strategy.Refund(payment.Reference, payment.Amount);
        if (refund.Success) { payment.Status = PaymentStatus.Refunded; await db.SaveChangesAsync(); }
        return refund;
    }

    public async Task<PaymentResult> ConfirmCashAsync(int orderId, decimal collected)
    {
        var payment = await db.Set<Payment>().Where(p => p.OrderId == orderId && p.Method == PaymentMethod.Cod)
                                       .OrderByDescending(p => p.Id).FirstOrDefaultAsync();
        if (payment is null) return PaymentResult.Declined("Err.NotCodOrder");
        if (payment.Status == PaymentStatus.Paid) return PaymentResult.Paid(payment.Reference ?? "COD");
        if (collected != payment.Amount) return PaymentResult.Declined("Err.CashMismatch");   // BR14: cash = rounded total

        payment.Status = PaymentStatus.Paid;
        payment.Reference = $"COD-{orderId}";
        await db.SaveChangesAsync();
        return PaymentResult.Paid(payment.Reference);
    }
}

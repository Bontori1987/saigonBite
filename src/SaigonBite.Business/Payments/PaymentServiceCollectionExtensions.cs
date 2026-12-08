// ---------------------------------------------------------------------------
// Version  : 2.0  (29 Nov 2026, M1 (Hua Thuc Nhi))
// Changed  : Moved to the business layer and renamed to match it. AddDbContext
//            is not registered here any more: AddSaigonBite already registers
//            AppDbContext, and registering it twice would give the payment
//            module its own connection.
// Previous : 1.1 (29 Nov 2026, M1), itself merged from M3's 1.0
// ---------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SaigonBite.Domain.Payments;

namespace SaigonBite.Business.Payments;

/// <summary>
/// One registration point for the whole payment module.
/// NFR2b asks that adding a payment method cost one new class plus one line here, so every
/// payment type the application knows about is listed in <see cref="AddSaigonBitePayments"/>
/// and nowhere else. Called from DependencyInjection.AddSaigonBite.
/// </summary>
public static class PaymentServiceCollectionExtensions
{
    public static IServiceCollection AddSaigonBitePayments(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // ---- options -------------------------------------------------------
        // PaymentOptions carries the COD ceiling used by BR14. The binding is optional: when
        // appsettings.json has no "Payments" section the class keeps its default, which is
        // PricingPolicy.CashLimit. That keeps the 1,000,000 VND figure declared once (NFR2a).
        services.Configure<PaymentOptions>(configuration.GetSection("Payments"));

        // Failure rate and latency of the fake gateway, so a demo can be made to fail on
        // purpose without recompiling.
        services.Configure<MockGatewayOptions>(configuration.GetSection("Payments:MockGateway"));

        // Configure<T> only publishes IOptions<T>. CodPayment and MockPaymentGateway take the
        // option classes directly, so the bare types are published too. Resolving through
        // IOptions<T> rather than re-binding keeps one source of truth for these values.
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<PaymentOptions>>().Value);
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<MockGatewayOptions>>().Value);

        // ---- strategies: one line per payment method (NFR2b) ---------------
        services.AddSingleton<IPaymentStrategy, MoMoPayment>();
        services.AddSingleton<IPaymentStrategy, VnPayPayment>();
        services.AddSingleton<IPaymentStrategy, ApplePayPayment>();
        services.AddSingleton<IPaymentStrategy, PayPalPayment>();
        services.AddSingleton<IPaymentStrategy, CodPayment>();
        services.AddSingleton<IPaymentStrategy, ZaloPayPayment>();

        // The resolver receives IEnumerable<IPaymentStrategy>, so it picks up every strategy
        // registered above without being edited itself. It is also the only place BR13 is
        // enforced.
        services.AddSingleton<PaymentStrategyResolver>();

        // Stateless fake gateway, safe as a singleton. Swap this line for a real gateway client
        // later; nothing else in the module changes.
        services.AddSingleton<IMockPaymentGateway, MockPaymentGateway>();

        // Scoped, not singleton: PaymentService depends on AppDbContext, which AddSaigonBite
        // registers scoped. A singleton here would capture one DbContext for the lifetime of
        // the process.
        services.AddScoped<IPaymentService, PaymentService>();

        return services;
    }
}

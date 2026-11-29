using SaigonBite.Domain.Payments;

namespace SaigonBite.Web.Payments;

public static class PaymentServiceCollectionExtensions
{
    /// <summary>Program.cs: builder.Services.AddSaigonBitePayments(builder.Configuration);
    /// Adding a 6th payment method = one new class in Domain + one line below (NFR2b).</summary>
    public static IServiceCollection AddSaigonBitePayments(this IServiceCollection services, IConfiguration config)
    {
        services.AddSingleton(config.GetSection("Payments").Get<PaymentOptions>() ?? new PaymentOptions());
        services.AddSingleton(config.GetSection("MockGateway").Get<MockGatewayOptions>() ?? new MockGatewayOptions());
        services.AddSingleton<IMockPaymentGateway, MockPaymentGateway>();

        services.AddScoped<IPaymentStrategy, MoMoPayment>();
        services.AddScoped<IPaymentStrategy, VnPayPayment>();
        services.AddScoped<IPaymentStrategy, ApplePayPayment>();
        services.AddScoped<IPaymentStrategy, PayPalPayment>();
        services.AddScoped<IPaymentStrategy, CodPayment>();

        services.AddScoped<PaymentStrategyResolver>();
        return services;
    }
}

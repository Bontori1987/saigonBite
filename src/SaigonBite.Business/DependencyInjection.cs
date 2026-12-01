using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SaigonBite.Business.Accounts;
using SaigonBite.Business.Auditing;
using SaigonBite.Business.Common;
using SaigonBite.Business.Hubs;
using SaigonBite.Business.Options;
using SaigonBite.Business.Reports;
using SaigonBite.Business.Seed;
using SaigonBite.Business.Settings;
using SaigonBite.Data;
using SaigonBite.Data.Entities;
using SaigonBite.Business.Payments;
using SaigonBite.Business.Orders;
using SaigonBite.Business.Vouchers;
using SaigonBite.Business.Menu;
using SaigonBite.Business.Deliveries;

namespace SaigonBite.Business;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the data and business layers. The presentation layer calls only this method, so controllers
    /// depend on service interfaces and never on AppDbContext (NFR2). Teammates register their services here too.
    /// </summary>
    public static IServiceCollection AddSaigonBite(this IServiceCollection services, IConfiguration config)
    {
        services.AddDbContext<AppDbContext>(o =>
            o.UseSqlServer(config.GetConnectionString("SaigonBite")));

        services.Configure<PricingPolicy>(config.GetSection(PricingPolicy.Section));
        services.AddSingleton<IClock, VietnamClock>();
        services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();

        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<IAuthService, AuthService>();

        // UC2 Manage Hubs & Capacity and report R2 (523C0007)
        services.AddScoped<IHubLoadCalculator, HubLoadCalculator>();
        services.AddScoped<IHubService, HubService>();
        services.AddScoped<ISystemSettingService, SystemSettingService>();
        services.AddScoped<IHubUtilizationReportService, HubUtilizationReportService>();

        // UC1 / UC4 (523C0021)
        services.AddSaigonBitePayments(config);
        services.AddScoped<IOrderService, OrderService>();
        services.AddScoped<IVoucherService, VoucherService>();
        services.AddScoped<DbSeeder>();

        // UC3 / UC5 / UC6 / R1 (523K0043), ported onto the shared skeleton
        services.AddScoped<IMenuService, MenuService>();
        services.AddScoped<IBrandService, BrandService>();
        services.AddScoped<IRegistrationService, RegistrationService>();
        services.AddScoped<IOrderTransitionService, OrderTransitionService>();
        services.AddScoped<IDeliveryService, DeliveryService>();
        services.AddScoped<IRevenueReportService, RevenueReportService>();
        return services;
    }
}

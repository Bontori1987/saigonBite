using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SaigonBite.Business.Auditing;
using SaigonBite.Business.Common;
using SaigonBite.Business.Hubs;
using SaigonBite.Business.Options;
using SaigonBite.Business.Orders;
using SaigonBite.Business.Payments;
using SaigonBite.Business.Reports;
using SaigonBite.Business.Settings;
using SaigonBite.Business.Vouchers;
using SaigonBite.Data;
using SaigonBite.Data.Entities;
using SaigonBite.Domain.Payments;

namespace SaigonBite.Tests;

/// <summary>
/// A throw-away SQL Server LocalDB database per test, created from the EF Core model (same CHECK constraints,
/// unique indexes, rowversion and case-insensitive collation as production). Dropped on dispose.
/// </summary>
public sealed class TestDb : IAsyncDisposable
{
    public static readonly DateTime Now = new(2026, 11, 20, 14, 0, 0);

    public string ConnectionString { get; }
    public FixedClock Clock { get; } = new(Now);
    public IOptions<PricingPolicy> Policy { get; } = Microsoft.Extensions.Options.Options.Create(new PricingPolicy());
    public AppDbContext Db { get; }

    private TestDb(string cs)
    {
        ConnectionString = cs;
        Db = NewContext();
    }

    public static async Task<TestDb> CreateAsync()
    {
        var name = "SaigonBite_Test_" + Guid.NewGuid().ToString("N")[..12];
        var t = new TestDb($@"Server=(localdb)\MSSQLLocalDB;Database={name};Trusted_Connection=True;TrustServerCertificate=True");
        await t.Db.Database.EnsureCreatedAsync();
        return t;
    }

    public AppDbContext NewContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(ConnectionString).Options);

    // ------------- services wired by hand, exactly as DI does
    public HubLoadCalculator Load(AppDbContext? db = null) => new(db ?? Db, Policy);
    public AuditService Audit(AppDbContext? db = null) => new(db ?? Db, Clock);
    public HubService Hubs(AppDbContext? db = null)
    {
        db ??= Db;
        return new HubService(db, Load(db), Audit(db), Clock, Policy);
    }
    public SystemSettingService Settings(AppDbContext? db = null)
    {
        db ??= Db;
        return new SystemSettingService(db, Audit(db), Clock);
    }
    public HubUtilizationReportService R2() => new(Db, Load(), Clock);

    // ------------- UC1 / payment services (523C0021), wired exactly as AddSaigonBite does

    /// <summary>
    /// The five real strategies behind the simulated gateway. MockGatewayOptions.ApproveAll is on by
    /// default, so a charge either succeeds or is refused by a rule, never at random (A-03).
    /// </summary>
    public static PaymentStrategyResolver Resolver()
    {
        var gateway = new MockPaymentGateway(new MockGatewayOptions());
        var codOptions = new PaymentOptions();
        IPaymentStrategy[] strategies =
        [
            new MoMoPayment(gateway), new VnPayPayment(gateway), new ApplePayPayment(gateway),
            new PayPalPayment(gateway), new CodPayment(codOptions)
        ];
        return new PaymentStrategyResolver(strategies);
    }

    public PaymentService Payments(AppDbContext? db = null) => new(Resolver(), db ?? Db);

    public OrderService Orders(AppDbContext? db = null)
    {
        db ??= Db;
        return new OrderService(db, Load(db), Settings(db), Payments(db), Clock);
    }

    /// <summary>UC4 admin side (FR19), wired exactly as AddSaigonBite does.</summary>
    public VoucherService Vouchers(AppDbContext? db = null)
    {
        db ??= Db;
        return new VoucherService(db, Audit(db), Clock);
    }

    // ------------- data builders
    public StaffUser Admin { get; private set; } = null!;
    public Customer Customer { get; private set; } = null!;
    public Actor AdminActor => new(Admin.Id, UserRole.Admin);

    public async Task<TestDb> WithPeopleAsync()
    {
        Admin = new StaffUser { FullName = "Test Admin", Email = "admin@test.local", Role = UserRole.Admin, PasswordHash = "x", CreatedAt = Now };
        Customer = new LocalCustomer
        {
            FullName = "Test Customer", PhoneNumber = "0901111222", Role = UserRole.Customer, CustomerType = CustomerType.Local,
            PasswordHash = "x", CreatedAt = Now,
            Addresses = { new Address { Label = "Home", StreetOrHotel = "1 Le Loi", Latitude = 10.77m, Longitude = 106.70m } }
        };
        Db.AddRange(Admin, Customer);
        await Db.SaveChangesAsync();
        return this;
    }

    public Actor CustomerActor => new(Customer.Id, UserRole.Customer);

    /// <summary>A second customer, of the other type, for the BR13 and NFR4 cases.</summary>
    public ForeignTourist Tourist { get; private set; } = null!;
    public Actor TouristActor => new(Tourist.Id, UserRole.Customer);

    public async Task<TestDb> WithTouristAsync()
    {
        Tourist = new ForeignTourist
        {
            FullName = "Test Tourist", Email = "tourist@test.local", Role = UserRole.Customer,
            CustomerType = CustomerType.Tourist, PassportNumber = "X1234567", Nationality = "France",
            PasswordHash = "x", CreatedAt = Now,
            Addresses = { new Address { Label = "Hotel", StreetOrHotel = "20 Dong Khoi", Latitude = 10.77m, Longitude = 106.70m } }
        };
        Db.Add(Tourist);
        await Db.SaveChangesAsync();
        return this;
    }

    public async Task<MenuItem> MenuItemAsync(Brand brand, string nameEn, decimal price,
                                              bool available = true, bool deleted = false)
    {
        var m = new MenuItem
        {
            BrandId = brand.Id, NameEn = nameEn, NameVi = nameEn, Category = "Main",
            Price = price, IsAvailable = available, IsDeleted = deleted
        };
        Db.MenuItems.Add(m);
        await Db.SaveChangesAsync();
        return m;
    }

    public async Task<Voucher> VoucherAsync(string code, VoucherType type, decimal value,
                                            decimal? maxDiscount = null, decimal minSubtotal = 0,
                                            bool active = true, int validFromDays = -7, int validToDays = 7)
    {
        // Today is a default interface member on IClock, so it is reached through the interface.
        var today = ((IClock)Clock).Today;

        // CK_VOUCHER_Percent requires a cap on every percent voucher, so a test that does not care
        // about the cap gets one high enough never to bite instead of a null the database refuses.
        if (type == VoucherType.Percent) maxDiscount ??= 1_000_000m;

        var v = new Voucher
        {
            Code = code, Type = type, Value = value, MaxDiscount = maxDiscount, MinSubtotal = minSubtotal,
            IsActive = active, ValidFrom = today.AddDays(validFromDays), ValidTo = today.AddDays(validToDays)
        };
        Db.Vouchers.Add(v);
        await Db.SaveChangesAsync();
        return v;
    }

    /// <summary>Sets the city-wide heavy-rain flag through the real service, so BR5 reads it as production does.</summary>
    public async Task SetRainAsync(bool on) => Assert.True((await Settings().SetHeavyRainAsync(on, AdminActor)).Succeeded);

    public async Task<Brand> BrandAsync(string name = "Pho Express")
    {
        var b = new Brand { Name = name, Description = "test" };
        Db.Brands.Add(b);
        await Db.SaveChangesAsync();
        return b;
    }

    public async Task<Hub> HubAsync(string name, int capacity, Brand brand, bool active = true,
                                    decimal latitude = 10.77m, decimal longitude = 106.70m)
    {
        var h = new Hub
        {
            Name = name, District = "District 1", StreetAddress = "1 Test St", Latitude = latitude, Longitude = longitude,
            KitchenCapacity = capacity, IsActive = active, DeactivatedAt = active ? null : Now.AddDays(-5),
            HubBrands = { new HubBrand { BrandId = brand.Id } }
        };
        Db.Hubs.Add(h);
        await Db.SaveChangesAsync();
        return h;
    }

    private int _seq;

    /// <summary>Adds an order with a price snapshot and the status history of every step it went through.</summary>
    public Order Order(Hub hub, OrderStatus status, DateTime placedAt, decimal quietDiscount = 0,
                       DateTime? confirmedAt = null, DateTime? readyAt = null, decimal total = 100_000)
    {
        var o = new Order
        {
            Code = $"T-{++_seq:D5}", CustomerId = Customer.Id, HubId = hub.Id, AddressId = Customer.Addresses[0].Id,
            Status = status, PaymentMethod = PaymentMethod.COD, PlacedAt = placedAt, RoundedTotal = total,
            Snapshot = new PriceSnapshot { PlacedAt = placedAt, ActiveOrdersAtHub = 0, HubCapacity = hub.KitchenCapacity, Subtotal = 100_000, QuietDiscount = quietDiscount, RoundedTotal = total, RawTotal = total }
        };
        o.History.Add(new OrderStatusHistory { ToStatus = OrderStatus.Placed, ActorId = Customer.Id, At = placedAt });
        if (confirmedAt is { } c) o.History.Add(new OrderStatusHistory { FromStatus = OrderStatus.Placed, ToStatus = OrderStatus.Confirmed, ActorId = Admin.Id, At = c });
        if (readyAt is { } r) o.History.Add(new OrderStatusHistory { FromStatus = OrderStatus.Preparing, ToStatus = OrderStatus.Ready, ActorId = Admin.Id, At = r });
        Db.Orders.Add(o);
        return o;
    }

    public async Task OrdersAsync(Hub hub, OrderStatus status, int count)
    {
        for (var i = 0; i < count; i++) Order(hub, status, Now.AddMinutes(-30));
        await Db.SaveChangesAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await Db.Database.EnsureDeletedAsync();
        await Db.DisposeAsync();
    }
}

public static class Inputs
{
    public static HubInput Valid(string name, params int[] brandIds) => new()
    {
        Name = name, District = "District 3", StreetAddress = "210 Vo Van Tan", Latitude = 10.7769m, Longitude = 106.6880m,
        KitchenCapacity = "50", BrandIds = brandIds.ToList()
    };
}

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SaigonBite.Business.Common;
using SaigonBite.Data;
using SaigonBite.Data.Entities;

namespace SaigonBite.Business.Seed;

/// <summary>
/// Demo and test data (section 2.4.3: 10 hubs, 300 menu items, about 1,000 orders). Deterministic: the same
/// random seed always gives the same data, relative to "today". Runs only on an empty database.
/// The demo password comes from configuration (Seed:DemoPassword); see the README for the demo accounts.
/// </summary>
public sealed class DbSeeder
{
    private readonly AppDbContext _db;
    private readonly IClock _clock;
    private readonly IPasswordHasher<User> _hasher;
    private readonly Random _rng = new(2026);
    private int _orderSeq;

    public DbSeeder(AppDbContext db, IClock clock, IPasswordHasher<User> hasher)
    {
        _db = db;
        _clock = clock;
        _hasher = hasher;
    }

    public async Task SeedAsync(string demoPassword, int historicOrders = 1000)
    {
        var now = _clock.Now;

        // UC4 vouchers are topped up before the guard below, not inside it. The guard protects the
        // bulk demo data, which must not be generated twice; but the sample vouchers were added
        // after the development database had already been seeded, so putting them under the guard
        // would mean they never appear and FR20 has nothing to demonstrate its messages with.
        await EnsureVouchersAsync(now);

        if (await _db.Hubs.IgnoreQueryFilters().AnyAsync()) return;
        var hash = _hasher.HashPassword(null!, demoPassword);

        // ---------------- brands and menu (UC3 data)
        var brands = new[]
        {
            Brand("Pho Express", "Northern-style beef and chicken pho", "Pho", ("Pho Bo Tai", "Phở bò tái", 55000), ("Pho Ga", "Phở gà", 50000), ("Pho Bo Vien", "Phở bò viên", 52000), ("Pho Dac Biet", "Phở đặc biệt", 69000), ("Pho Chay", "Phở chay", 48000)),
            Brand("Banh Mi Corner", "Saigon banh mi and sides", "Banh mi", ("Banh Mi Thit", "Bánh mì thịt", 30000), ("Banh Mi Ga", "Bánh mì gà", 32000), ("Banh Mi Op La", "Bánh mì ốp la", 28000), ("Banh Mi Xiu Mai", "Bánh mì xíu mại", 33000), ("Banh Mi Chay", "Bánh mì chay", 27000)),
            Brand("Green Bowl", "Salads and rice bowls", "Bowl", ("Goi Cuon Bowl", "Gỏi cuốn bowl", 65000), ("Tofu Rice Bowl", "Cơm đậu hũ", 59000), ("Chicken Salad", "Gỏi gà", 62000), ("Mango Salad", "Gỏi xoài", 58000), ("Brown Rice Bowl", "Cơm gạo lứt", 60000)),
            Brand("Com Tam Saigon", "Broken rice with grilled pork", "Rice", ("Com Tam Suon", "Cơm tấm sườn", 50000), ("Com Tam Bi Cha", "Cơm tấm bì chả", 52000), ("Com Tam Ga", "Cơm tấm gà", 49000), ("Com Tam Dac Biet", "Cơm tấm đặc biệt", 72000), ("Com Tam Op La", "Cơm tấm ốp la", 45000)),
            Brand("Bun Bo Hue House", "Spicy Hue beef noodle soup", "Noodles", ("Bun Bo Hue", "Bún bò Huế", 60000), ("Bun Bo Gio Heo", "Bún bò giò heo", 65000), ("Bun Rieu", "Bún riêu", 55000), ("Bun Thit Nuong", "Bún thịt nướng", 55000), ("Bun Cha", "Bún chả", 58000)),
            Brand("Che & Tea Bar", "Sweet soups and milk tea", "Dessert", ("Che Ba Mau", "Chè ba màu", 25000), ("Tra Sua", "Trà sữa", 35000), ("Ca Phe Sua Da", "Cà phê sữa đá", 29000), ("Sinh To Bo", "Sinh tố bơ", 39000), ("Tra Dao", "Trà đào", 32000))
        };
        _db.Brands.AddRange(brands);

        // ---------------- hubs (UC2). Live loads match the Part 2 mockups.
        var hubs = new[]
        {
            Hub("Pho Express Hub", "District 1", "128 Nguyen Hue", 10.774m, 106.703m, 40, brands[0], brands[2]),
            Hub("Banh Mi Corner Hub", "Binh Thanh", "45 Dien Bien Phu", 10.799m, 106.711m, 50, brands[1], brands[0]),
            Hub("Saigon Central Hub", "District 3", "210 Vo Van Tan", 10.776m, 106.689m, 50, brands[0], brands[1], brands[2]),
            Hub("Green Bowl Hub", "Thu Duc", "12 Vo Van Ngan", 10.850m, 106.771m, 20, brands[2]),
            Hub("Riverside Hub", "District 7", "8 Nguyen Luong Bang", 10.729m, 106.721m, 30, brands[1]),
            Hub("Cho Lon Hub", "District 5", "99 Tran Hung Dao", 10.754m, 106.667m, 25, brands[3]),
            Hub("Tan Binh Hub", "Tan Binh", "30 Cong Hoa", 10.801m, 106.652m, 35, brands[3], brands[4]),
            Hub("Phu Nhuan Hub", "Phu Nhuan", "77 Phan Xich Long", 10.800m, 106.689m, 30, brands[5], brands[2]),
            Hub("Go Vap Hub", "Go Vap", "15 Quang Trung", 10.827m, 106.680m, 25, brands[4], brands[3]),
            Hub("Thao Dien Hub", "Thu Duc", "21 Xuan Thuy", 10.803m, 106.733m, 40, brands[0], brands[5])
        };
        _db.Hubs.AddRange(hubs);

        // ---------------- accounts (UC5 data)
        var admin = Staff("Nguyen Minh Duc", "admin@saigonbite.test", UserRole.Admin, null, hash, now);
        var admin2 = Staff("Second Admin", "admin2@saigonbite.test", UserRole.Admin, null, hash, now);
        var kitchen = Staff("Kitchen Pho Express", "kitchen.phoexpress@saigonbite.test", UserRole.KitchenStaff, hubs[0], hash, now);
        var shippers = Enumerable.Range(1, 4).Select(i => Staff($"Shipper {i}", $"shipper{i}@saigonbite.test", UserRole.Shipper, null, hash, now)).ToList();
        _db.Staff.AddRange(new[] { admin, admin2, kitchen }.Concat(shippers));

        var customers = new List<Customer>
        {
            // No Email on purpose. FR5 and BR18 make the phone number a Local Customer's identifier,
            // and RegisterLocalAsync stores no email, so a Local Customer who signs up through the
            // app has none. Giving this one an email let it sign in by email as well - a path the
            // product does not actually offer, and the only Local row in the database that could do
            // it. The other thirty generated Local Customers already have no email.
            new LocalCustomer { FullName = "Tran Van An", PhoneNumber = "0901234567", CustomerType = CustomerType.Local },
            new ForeignTourist { FullName = "Emma Johnson", Email = "emma.tourist@saigonbite.test", PassportNumber = "C1234567", Nationality = "United Kingdom", CustomerType = CustomerType.Tourist }
        };
        string[] lastNames = { "Nguyen", "Tran", "Le", "Pham", "Hoang", "Vo", "Dang", "Bui", "Do", "Ngo" };
        string[] firstNames = { "Minh", "Lan", "Huong", "Tuan", "Thao", "Khanh", "Phuc", "Linh", "Quang", "Mai" };
        for (var i = 0; i < 30; i++)
            customers.Add(new LocalCustomer { FullName = $"{lastNames[i % 10]} {firstNames[(i * 3) % 10]}", PhoneNumber = $"09{_rng.Next(10000000, 99999999)}", CustomerType = CustomerType.Local });
        string[] countries = { "Australia", "Japan", "Korea", "France", "Germany", "United States", "Singapore" };
        for (var i = 0; i < 15; i++)
            customers.Add(new ForeignTourist { FullName = $"Guest {i + 1}", Email = $"guest{i + 1}@example.test", PassportNumber = $"P{_rng.Next(1000000, 9999999)}", Nationality = countries[i % countries.Length], CustomerType = CustomerType.Tourist });
        foreach (var c in customers)
        {
            c.Role = UserRole.Customer;
            c.PasswordHash = hash;
            c.IsVerified = true;
            c.CreatedAt = now.AddDays(-60);
            c.Addresses.Add(c is ForeignTourist
                ? new Address { Label = "Hotel", StreetOrHotel = "Rex Hotel, 141 Nguyen Hue", RoomNumber = _rng.Next(101, 920).ToString(), Latitude = 10.776m, Longitude = 106.701m }
                : new Address { Label = "Home", StreetOrHotel = $"{_rng.Next(1, 300)} Le Loi", Latitude = 10.70m + (decimal)_rng.NextDouble() * 0.15m, Longitude = 106.62m + (decimal)_rng.NextDouble() * 0.15m });
        }
        _db.Customers.AddRange(customers);


        await _db.SaveChangesAsync();

        _db.SystemSettings.Add(new SystemSetting { Key = SystemSetting.HeavyRainKey, Value = "Off", ChangedById = admin.Id, ChangedAt = now.AddHours(-3) });

        // ---------------- historic orders over the last 30 days
        var weights = new[] { 22, 19, 17, 10, 4, 3, 9, 6, 5, 5 };
        var choLonDeactivatedAt = now.Date.AddDays(-10).AddHours(9);
        var voucher = await _db.Vouchers.FirstAsync(v => v.Code == "SAIGON10");
        var orders = new List<Order>();
        while (orders.Count < historicOrders)
        {
            var hubIndex = Pick(weights);
            var placedAt = now.Date.AddDays(-_rng.Next(1, 31)).Add(MealTime());
            if (hubIndex == 5 && placedAt >= choLonDeactivatedAt) continue; // no orders after Cho Lon closed
            var roll = _rng.Next(100);
            var final = roll < 86 ? OrderStatus.Delivered : roll < 95 ? OrderStatus.Cancelled : OrderStatus.Failed;
            orders.Add(MakeOrder(hubs[hubIndex], customers, placedAt, final, admin, kitchen, shippers, voucher, rainDay: placedAt.Day % 6 == 0));
        }

        // ---------------- live orders today: the current hub loads of the UC2 mockups
        // (hub index, Confirmed+Preparing, Placed, Ready, OutForDelivery)
        var live = new[] { (0, 8, 2, 1, 1), (1, 31, 3, 2, 1), (2, 47, 5, 4, 3), (3, 7, 1, 0, 1), (4, 0, 0, 0, 0),
                           (6, 12, 2, 1, 0), (7, 4, 1, 0, 0), (8, 15, 2, 1, 1), (9, 9, 1, 1, 0) };
        foreach (var (hi, active, placed, ready, onTheWay) in live)
        {
            for (var i = 0; i < active; i++)
                orders.Add(MakeOrder(hubs[hi], customers, now.AddMinutes(-_rng.Next(15, 75)), i % 2 == 0 ? OrderStatus.Confirmed : OrderStatus.Preparing, admin, kitchen, shippers, voucher, false));
            for (var i = 0; i < placed; i++)
                orders.Add(MakeOrder(hubs[hi], customers, now.AddMinutes(-_rng.Next(1, 10)), OrderStatus.Placed, admin, kitchen, shippers, voucher, false));
            for (var i = 0; i < ready; i++)
                orders.Add(MakeOrder(hubs[hi], customers, now.AddMinutes(-_rng.Next(40, 80)), OrderStatus.Ready, admin, kitchen, shippers, voucher, false));
            for (var i = 0; i < onTheWay; i++)
                orders.Add(MakeOrder(hubs[hi], customers, now.AddMinutes(-_rng.Next(50, 90)), OrderStatus.OutForDelivery, admin, kitchen, shippers, voucher, false));
        }
        _db.Orders.AddRange(orders);

        hubs[5].IsActive = false;
        hubs[5].DeactivatedAt = choLonDeactivatedAt;
        hubs[5].DeactivatedById = admin.Id;
        _db.AuditLogs.Add(new AuditLog { ActorId = admin.Id, ActorRole = "Admin", At = choLonDeactivatedAt, Entity = "Hub", EntityId = hubs[5].Id.ToString(), Action = "Deactivate", OldValue = "{\"IsActive\":true}", NewValue = "{\"IsActive\":false}" });
        await _db.SaveChangesAsync();
    }

    // ------------------------------------------------------------------ helpers
    private Order MakeOrder(Hub hub, List<Customer> customers, DateTime placedAt, OrderStatus final, StaffUser admin,
                            StaffUser kitchen, List<StaffUser> shippers, Voucher voucher, bool rainDay)
    {
        var customer = customers[_rng.Next(customers.Count)];
        var items = hub.HubBrands.SelectMany(hb => hb.Brand!.MenuItems).ToList();
        var order = new Order
        {
            Code = $"SB-{placedAt:yyMMdd}-{++_orderSeq:D4}",
            Customer = customer,
            Hub = hub,
            Address = customer.Addresses[0],
            PlacedAt = placedAt,
            Status = final
        };
        var lineCount = _rng.Next(1, 4);
        foreach (var item in items.OrderBy(_ => _rng.Next()).Take(lineCount))
            order.Lines.Add(new OrderLine { MenuItem = item, UnitPrice = item.Price, Quantity = _rng.Next(1, 4) });

        // Price snapshot computed with the BR rules (FR25-FR31), so the seed data is consistent with pricing.
        var s = order.Lines.Sum(l => l.UnitPrice * l.Quantity);
        // Load as two integers (A-06): active orders at placement, and the hub capacity. Quiet is "active x 100 < 30 x capacity".
        var capacity = hub.KitchenCapacity;
        var active = (int)Math.Round(_rng.Next(5, 95) * capacity / 100m);
        var q = active * 100 < 30 * capacity ? s * 0.10m : 0m;
        var useVoucher = s >= voucher.MinSubtotal && _rng.Next(10) == 0;
        var v = useVoucher ? Math.Min((s - q) * voucher.Value / 100m, voucher.MaxDiscount!.Value) : 0m;
        var f = s - q - v;
        var km = Math.Round(0.5m + (decimal)_rng.NextDouble() * 7.4m, 2);
        var d = s >= 300000 ? 0m : DeliveryFee(km);
        var t = placedAt.TimeOfDay;
        var rush = (t >= new TimeSpan(11, 0, 0) && t < new TimeSpan(13, 0, 0)) || (t >= new TimeSpan(17, 30, 0) && t < new TimeSpan(19, 30, 0));
        var r = d > 0 && rush ? d * 0.20m : 0m;
        var r2 = rainDay ? 10000m : 0m;
        var raw = f + d + r + r2;
        var total = Math.Floor((raw + 500m) / 1000m) * 1000m;
        order.RoundedTotal = total;
        order.VoucherId = useVoucher ? voucher.Id : null;
        order.Snapshot = new PriceSnapshot
        {
            PlacedAt = placedAt, ActiveOrdersAtHub = active, HubCapacity = capacity, IsHeavyRain = rainDay, DistanceKm = km, Subtotal = s, QuietDiscount = q,
            VoucherDiscount = v, FoodTotal = f, DeliveryFee = d, RushSurcharge = r, RainSurcharge = r2, RawTotal = raw, RoundedTotal = total
        };

        var local = customer.CustomerType == CustomerType.Local;
        order.PaymentMethod = total <= 1_000_000 && _rng.Next(3) == 0 ? PaymentMethod.COD
            : local ? (_rng.Next(2) == 0 ? PaymentMethod.MoMo : PaymentMethod.VNPay)
                    : (_rng.Next(2) == 0 ? PaymentMethod.ApplePay : PaymentMethod.PayPal);
        var cod = order.PaymentMethod == PaymentMethod.COD;
        order.IsCashCollected = cod && final == OrderStatus.Delivered;
        order.Payments.Add(new Payment
        {
            Method = order.PaymentMethod, Kind = PaymentKind.Charge, Amount = total, CreatedAt = placedAt,
            Status = cod ? (final == OrderStatus.Delivered ? PaymentStatus.Paid : PaymentStatus.Pending) : PaymentStatus.Paid,
            GatewayRef = cod ? null : $"MOCK-{_rng.Next(100000, 999999)}"
        });

        // Status history: one row per transition (FR47), with realistic minutes between steps.
        var at = placedAt;
        Step(order, null, OrderStatus.Placed, customer, at);
        if (final == OrderStatus.Placed) return order;
        if (final == OrderStatus.Cancelled && _rng.Next(10) < 6)
        {
            Step(order, OrderStatus.Placed, OrderStatus.Cancelled, customer, at = at.AddMinutes(_rng.Next(1, 6)), "Changed my mind");
            Refund(order, at);
            return order;
        }
        Step(order, OrderStatus.Placed, OrderStatus.Confirmed, kitchen, at = at.AddMinutes(_rng.Next(1, 6)));
        if (final == OrderStatus.Cancelled)
        {
            order.CancelReason = "Ingredient shortage";
            Step(order, OrderStatus.Confirmed, OrderStatus.Cancelled, admin, at = at.AddMinutes(_rng.Next(2, 10)), order.CancelReason);
            Refund(order, at);
            return order;
        }
        if (final == OrderStatus.Confirmed) return order;
        Step(order, OrderStatus.Confirmed, OrderStatus.Preparing, kitchen, at = at.AddMinutes(_rng.Next(1, 4)));
        if (final == OrderStatus.Preparing) return order;
        Step(order, OrderStatus.Preparing, OrderStatus.Ready, kitchen, at = at.AddMinutes(_rng.Next(9, 26)));
        if (final == OrderStatus.Ready) return order;
        var shipper = shippers[_rng.Next(shippers.Count)];
        order.Shipper = shipper;
        Step(order, OrderStatus.Ready, OrderStatus.OutForDelivery, shipper, at = at.AddMinutes(_rng.Next(3, 12)));
        if (final == OrderStatus.OutForDelivery) return order;
        if (final == OrderStatus.Failed)
        {
            order.DeliveryNote = "Customer not reachable";
            Step(order, OrderStatus.OutForDelivery, OrderStatus.Failed, shipper, at = at.AddMinutes(_rng.Next(15, 40)), order.DeliveryNote);
            Refund(order, at);
            return order;
        }
        Step(order, OrderStatus.OutForDelivery, OrderStatus.Delivered, shipper, at.AddMinutes(_rng.Next(10, 35)));
        return order;
    }

    private static void Step(Order o, OrderStatus? from, OrderStatus to, User actor, DateTime at, string? reason = null) =>
        o.History.Add(new OrderStatusHistory { FromStatus = from, ToStatus = to, Actor = actor, At = at, Reason = reason });

    private void Refund(Order o, DateTime at)
    {
        if (o.PaymentMethod == PaymentMethod.COD) return;
        o.Payments.Add(new Payment { Method = o.PaymentMethod, Kind = PaymentKind.Refund, Amount = o.RoundedTotal, Status = PaymentStatus.Refunded, CreatedAt = at, GatewayRef = $"MOCK-R{_rng.Next(100000, 999999)}" });
    }

    private static decimal DeliveryFee(decimal km) =>
        km <= 2m ? 15000m : km <= 5m ? 15000m + 5000m * Math.Ceiling(km - 2m) : 30000m + 7000m * Math.Ceiling(km - 5m);

    private TimeSpan MealTime()
    {
        var roll = _rng.Next(100);
        var minutes = roll < 40 ? _rng.Next(11 * 60, 13 * 60) : roll < 75 ? _rng.Next(17 * 60 + 30, 19 * 60 + 30) : _rng.Next(9 * 60, 21 * 60);
        return TimeSpan.FromMinutes(minutes);
    }

    /// <summary>
    /// UC4 sample vouchers (FR19, FR20). Inserts only the codes that are missing, so it is safe to
    /// call on every start and on a database that already holds demo data.
    ///
    /// The last three exist so each rejection message FR20 can produce has something to produce it
    /// with: a window that has closed, a promotion switched off, and a minimum no demo basket reaches.
    /// Deleted codes are looked up too, through IgnoreQueryFilters, so a voucher the admin removed is
    /// not quietly resurrected on the next start.
    /// </summary>
    public async Task EnsureVouchersAsync(DateTime now)
    {
        var today = DateOnly.FromDateTime(now);

        var wanted = new[]
        {
            new Voucher { Code = "SAIGON10",  Type = VoucherType.Percent, Value = 10,     MaxDiscount = 30_000, MinSubtotal =   100_000, ValidFrom = today.AddDays(-60), ValidTo = today.AddDays(60) },
            new Voucher { Code = "WELCOME50", Type = VoucherType.Fixed,   Value = 50_000,                       MinSubtotal =   150_000, ValidFrom = today.AddDays(-60), ValidTo = today.AddDays(60) },
            new Voucher { Code = "EXPIRED20", Type = VoucherType.Percent, Value = 20,     MaxDiscount = 50_000, MinSubtotal =         0, ValidFrom = today.AddDays(-90), ValidTo = today.AddDays(-30) },
            new Voucher { Code = "PAUSED15",  Type = VoucherType.Percent, Value = 15,     MaxDiscount = 40_000, MinSubtotal =         0, ValidFrom = today.AddDays(-30), ValidTo = today.AddDays(30), IsActive = false },
            new Voucher { Code = "BIGSPEND",  Type = VoucherType.Fixed,   Value = 100_000,                      MinSubtotal = 1_000_000, ValidFrom = today.AddDays(-30), ValidTo = today.AddDays(30) }
        };

        var existing = await _db.Vouchers.IgnoreQueryFilters().Select(v => v.Code).ToListAsync();
        var missing = wanted.Where(v => !existing.Contains(v.Code, StringComparer.OrdinalIgnoreCase)).ToList();
        if (missing.Count == 0) return;

        _db.Vouchers.AddRange(missing);
        await _db.SaveChangesAsync();
    }

    private int Pick(int[] weights)
    {
        var roll = _rng.Next(weights.Sum());
        for (var i = 0; i < weights.Length; i++)
        {
            if (roll < weights[i]) return i;
            roll -= weights[i];
        }
        return 0;
    }

    private Brand Brand(string name, string description, string category, params (string En, string Vi, long Price)[] dishes)
    {
        var b = new Brand { Name = name, Description = description };
        string[] sizes = { "Regular", "Large", "Combo", "Family", "Kids", "Extra", "Mini", "Double", "Special", "Light" };
        foreach (var (en, vi, price) in dishes)
            for (var i = 0; i < sizes.Length; i++)
                b.MenuItems.Add(new MenuItem
                {
                    NameEn = $"{en} ({sizes[i]})", NameVi = $"{vi} ({sizes[i]})", Category = category,
                    Price = price + i * 5000, IsAvailable = _rng.Next(20) != 0
                });
        return b;
    }

    private static Hub Hub(string name, string district, string street, decimal lat, decimal lng, int capacity, params Brand[] brands) =>
        new()
        {
            Name = name, District = district, StreetAddress = street, Latitude = lat, Longitude = lng, KitchenCapacity = capacity,
            HubBrands = brands.Select(b => new HubBrand { Brand = b }).ToList()
        };

    private static StaffUser Staff(string name, string email, UserRole role, Hub? hub, string hash, DateTime now) =>
        new() { FullName = name, Email = email, Role = role, Hub = hub, PasswordHash = hash, IsVerified = true, CreatedAt = now.AddDays(-90) };
}

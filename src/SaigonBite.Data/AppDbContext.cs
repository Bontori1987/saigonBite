using Microsoft.EntityFrameworkCore;
using SaigonBite.Data.Entities;

namespace SaigonBite.Data;

/// <summary>
/// Data-access layer: storage only, plus soft-delete filters, CHECK constraints and concurrency tokens
/// (section 2.4.3). No business rule lives here.
/// </summary>
public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<StaffUser> Staff => Set<StaffUser>();
    public DbSet<Address> Addresses => Set<Address>();
    public DbSet<VerificationCode> VerificationCodes => Set<VerificationCode>();
    public DbSet<Hub> Hubs => Set<Hub>();
    public DbSet<HubBrand> HubBrands => Set<HubBrand>();
    public DbSet<Brand> Brands => Set<Brand>();
    public DbSet<MenuItem> MenuItems => Set<MenuItem>();
    public DbSet<Voucher> Vouchers => Set<Voucher>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderLine> OrderLines => Set<OrderLine>();
    public DbSet<PriceSnapshot> PriceSnapshots => Set<PriceSnapshot>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<OrderStatusHistory> StatusHistory => Set<OrderStatusHistory>();
    public DbSet<SystemSetting> SystemSettings => Set<SystemSetting>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void ConfigureConventions(ModelConfigurationBuilder b)
    {
        // Enums are stored as readable strings (varchar), as in the ERD.
        b.Properties<UserRole>().HaveConversion<string>().HaveMaxLength(12).AreUnicode(false);
        b.Properties<CustomerType>().HaveConversion<string>().HaveMaxLength(7).AreUnicode(false);
        b.Properties<OrderStatus>().HaveConversion<string>().HaveMaxLength(16).AreUnicode(false);
        b.Properties<PaymentMethod>().HaveConversion<string>().HaveMaxLength(10).AreUnicode(false);
        b.Properties<PaymentKind>().HaveConversion<string>().HaveMaxLength(7).AreUnicode(false);
        b.Properties<PaymentStatus>().HaveConversion<string>().HaveMaxLength(9).AreUnicode(false);
        b.Properties<VoucherType>().HaveConversion<string>().HaveMaxLength(7).AreUnicode(false);
        b.Properties<VerificationChannel>().HaveConversion<string>().HaveMaxLength(5).AreUnicode(false);
        b.Properties<DateTime>().HaveColumnType("datetime2");
    }

    protected override void OnModelCreating(ModelBuilder mb)
    {
        // ---------- USERS (table-per-hierarchy, BR18)
        mb.Entity<User>(e =>
        {
            e.ToTable("USERS", t =>
            {
                t.HasCheckConstraint("CK_USERS_KitchenStaffHub",
                    "([Role] = 'KitchenStaff' AND [HubId] IS NOT NULL) OR ([Role] <> 'KitchenStaff' AND [HubId] IS NULL)");
                t.HasCheckConstraint("CK_USERS_Phone",
                    "[PhoneNumber] IS NULL OR ([PhoneNumber] LIKE '0[35789][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9]')");
            });
            e.HasDiscriminator<string>("UserType")
                .HasValue<LocalCustomer>("Local")
                .HasValue<ForeignTourist>("Tourist")
                .HasValue<StaffUser>("Staff");
            e.Property<string>("UserType").HasMaxLength(7).IsUnicode(false);
            e.Property(u => u.FullName).HasMaxLength(100);
            e.Property(u => u.Email).HasMaxLength(256);
            e.Property(u => u.PasswordHash).HasMaxLength(200);
            e.HasIndex(u => u.Email).IsUnique().HasFilter("[Email] IS NOT NULL");
        });
        mb.Entity<Customer>().Property(c => c.CustomerType).HasColumnName("CustomerType");
        mb.Entity<LocalCustomer>(e =>
        {
            e.Property(c => c.PhoneNumber).HasColumnName("PhoneNumber").HasMaxLength(10).IsFixedLength().IsUnicode(false);
            e.HasIndex(c => c.PhoneNumber).IsUnique().HasFilter("[PhoneNumber] IS NOT NULL");
        });
        mb.Entity<ForeignTourist>(e =>
        {
            e.Property(c => c.PassportNumber).HasColumnName("PassportNumber").HasMaxLength(9).IsUnicode(false);
            e.Property(c => c.Nationality).HasColumnName("Nationality").HasMaxLength(60);
            e.HasIndex(c => new { c.PassportNumber, c.Nationality }).IsUnique()
                .HasFilter("[PassportNumber] IS NOT NULL AND [Nationality] IS NOT NULL");
        });
        mb.Entity<StaffUser>().HasOne(s => s.Hub).WithMany().HasForeignKey(s => s.HubId);

        mb.Entity<Address>(e =>
        {
            e.ToTable("ADDRESS");
            e.Property(a => a.Label).HasMaxLength(50);
            e.Property(a => a.StreetOrHotel).HasMaxLength(200);
            e.Property(a => a.RoomNumber).HasMaxLength(10);
            e.Property(a => a.Latitude).HasPrecision(9, 6);
            e.Property(a => a.Longitude).HasPrecision(9, 6);
            e.HasOne(a => a.Customer).WithMany(c => c.Addresses).HasForeignKey(a => a.CustomerId);
            e.HasQueryFilter(a => !a.IsDeleted);
        });

        mb.Entity<VerificationCode>(e =>
        {
            e.ToTable("VERIFICATION_CODE");
            e.Property(v => v.CodeHash).HasMaxLength(100);
        });

        // ---------- HUB (UC2) and HUB_BRAND
        mb.Entity<Hub>(e =>
        {
            e.ToTable("HUB", t => t.HasCheckConstraint("CK_HUB_KitchenCapacity", "[KitchenCapacity] BETWEEN 1 AND 200"));
            e.Property(h => h.Name).HasMaxLength(100);
            e.Property(h => h.District).HasMaxLength(50);
            e.Property(h => h.StreetAddress).HasMaxLength(200);
            e.Property(h => h.Latitude).HasPrecision(9, 6);
            e.Property(h => h.Longitude).HasPrecision(9, 6);
            e.Property(h => h.RowVersion).IsRowVersion();
            // Names stay reserved after a soft delete; SQL Server's default collation makes this case-insensitive.
            e.HasIndex(h => h.Name).IsUnique();
            e.HasOne(h => h.DeactivatedBy).WithMany().HasForeignKey(h => h.DeactivatedById);
            // Customers and staff never see a deactivated hub; Admin lists and reports opt out (FR11).
            e.HasQueryFilter(h => h.IsActive);
        });
        mb.Entity<HubBrand>(e =>
        {
            e.ToTable("HUB_BRAND");
            e.HasKey(x => new { x.HubId, x.BrandId });
            e.HasOne(x => x.Hub).WithMany(h => h.HubBrands).HasForeignKey(x => x.HubId);
            e.HasOne(x => x.Brand).WithMany(b => b.HubBrands).HasForeignKey(x => x.BrandId);
        });

        // ---------- BRAND, MENU_ITEM (UC3)
        mb.Entity<Brand>(e =>
        {
            e.ToTable("BRAND");
            e.Property(b => b.Name).HasMaxLength(100);
            e.Property(b => b.Description).HasMaxLength(500);
            e.Property(b => b.LogoUrl).HasMaxLength(300);
            e.HasIndex(b => b.Name).IsUnique();
            e.HasQueryFilter(b => !b.IsDeleted);
        });
        mb.Entity<MenuItem>(e =>
        {
            e.ToTable("MENU_ITEM", t => t.HasCheckConstraint("CK_MENU_ITEM_Price", "[Price] > 0"));
            e.Property(m => m.NameEn).HasMaxLength(100);
            e.Property(m => m.NameVi).HasMaxLength(100);
            e.Property(m => m.Category).HasMaxLength(50);
            e.Property(m => m.ImageUrl).HasMaxLength(300);
            e.Property(m => m.Price).HasPrecision(18, 2);
            e.HasOne(m => m.Brand).WithMany(b => b.MenuItems).HasForeignKey(m => m.BrandId);
            e.HasQueryFilter(m => !m.IsDeleted);
        });

        // ---------- VOUCHER (UC4)
        mb.Entity<Voucher>(e =>
        {
            e.ToTable("VOUCHER", t =>
            {
                t.HasCheckConstraint("CK_VOUCHER_Percent",
                    "[Type] <> 'Percent' OR ([Value] BETWEEN 1 AND 100 AND [MaxDiscount] IS NOT NULL)");
                t.HasCheckConstraint("CK_VOUCHER_Fixed", "[Type] <> 'Fixed' OR [Value] > 0");
                t.HasCheckConstraint("CK_VOUCHER_Dates", "[ValidTo] >= [ValidFrom]");
            });
            e.Property(v => v.Code).HasMaxLength(30).IsUnicode(false);
            e.Property(v => v.Value).HasPrecision(18, 2);
            e.Property(v => v.MaxDiscount).HasPrecision(18, 2);
            e.Property(v => v.MinSubtotal).HasPrecision(18, 2);

            // FR19: unique while the voucher exists. Filtered on IsDeleted so a code becomes free
            // again after a delete — the admin who mistyped "SAIGN10" can delete it and type it
            // properly. Orders reference the old row by Id, never by code, so nothing is ambiguous.
            e.HasIndex(v => v.Code).IsUnique().HasFilter("[IsDeleted] = 0");

            // FR19 delete. Note the filter is on IsDeleted and never on IsActive: an inactive
            // voucher must stay visible so FR20 can tell the customer it is no longer active.
            e.HasQueryFilter(v => !v.IsDeleted);
        });

        // ---------- ORDERS and children (UC1, UC6)
        mb.Entity<Order>(e =>
        {
            e.ToTable("ORDERS");
            e.Property(o => o.Code).HasMaxLength(20).IsUnicode(false);
            e.Property(o => o.CancelReason).HasMaxLength(300);
            e.Property(o => o.DeliveryNote).HasMaxLength(300);
            e.Property(o => o.RowVersion).IsRowVersion();
            e.Property(o => o.RoundedTotal).HasPrecision(18, 2);
            e.HasIndex(o => o.Code).IsUnique();
            e.HasIndex(o => new { o.HubId, o.Status });          // hub load (NFR1)
            e.HasIndex(o => new { o.CustomerId, o.PlacedAt });   // order history
            e.HasOne(o => o.Customer).WithMany().HasForeignKey(o => o.CustomerId);
            e.HasOne(o => o.Shipper).WithMany().HasForeignKey(o => o.ShipperId);
            e.HasOne(o => o.Hub).WithMany(h => h.Orders).HasForeignKey(o => o.HubId);
            e.HasOne(o => o.Address).WithMany().HasForeignKey(o => o.AddressId);
            e.HasOne(o => o.Voucher).WithMany().HasForeignKey(o => o.VoucherId);
        });
        mb.Entity<OrderLine>(e =>
        {
            e.ToTable("ORDER_LINE", t => t.HasCheckConstraint("CK_ORDER_LINE_Quantity", "[Quantity] BETWEEN 1 AND 20"));
            e.Property(l => l.UnitPrice).HasPrecision(18, 2);
            e.HasOne(l => l.Order).WithMany(o => o.Lines).HasForeignKey(l => l.OrderId);
            e.HasOne(l => l.MenuItem).WithMany().HasForeignKey(l => l.MenuItemId);
        });
        mb.Entity<PriceSnapshot>(e =>
        {
            e.ToTable("PRICE_SNAPSHOT", t => t.HasCheckConstraint("CK_PRICE_SNAPSHOT_Capacity", "[HubCapacity] BETWEEN 1 AND 200"));
            e.HasKey(s => s.OrderId);
            e.HasOne(s => s.Order).WithOne(o => o.Snapshot).HasForeignKey<PriceSnapshot>(s => s.OrderId);
            e.Property(s => s.DistanceKm).HasPrecision(5, 2);
            foreach (var p in new[] { "Subtotal", "QuietDiscount", "VoucherDiscount", "FoodTotal", "DeliveryFee",
                                       "RushSurcharge", "RainSurcharge", "RawTotal" })
                e.Property(p).HasPrecision(18, 4);
            e.Property(s => s.RoundedTotal).HasPrecision(18, 2);   // the stored, rounded amount (NFR6a)

            // BR17: the voucher's terms at placement. Same precision as VOUCHER so a re-price
            // reproduces the original figure exactly rather than something rounded on the way in.
            e.Property(s => s.VoucherType).HasConversion<string>().HasMaxLength(7).IsUnicode(false);
            e.Property(s => s.VoucherValue).HasPrecision(18, 2);
            e.Property(s => s.VoucherMaxDiscount).HasPrecision(18, 2);
            e.Property(s => s.VoucherMinSubtotal).HasPrecision(18, 2);
        });
        mb.Entity<Payment>(e =>
        {
            e.ToTable("PAYMENT");
            e.Property(p => p.GatewayRef).HasMaxLength(40).IsUnicode(false);
            e.Property(p => p.Amount).HasPrecision(18, 2);
            e.HasIndex(p => p.OrderId);
            e.HasOne(p => p.Order).WithMany(o => o.Payments).HasForeignKey(p => p.OrderId);
        });
        mb.Entity<OrderStatusHistory>(e =>
        {
            e.ToTable("ORDER_STATUS_HISTORY");
            e.Property(h => h.Reason).HasMaxLength(300);
            e.HasIndex(h => new { h.OrderId, h.At });
            e.HasOne(h => h.Order).WithMany(o => o.History).HasForeignKey(h => h.OrderId);
            e.HasOne(h => h.Actor).WithMany().HasForeignKey(h => h.ActorId);
        });

        // ---------- SYSTEM_SETTING, AUDIT_LOG
        mb.Entity<SystemSetting>(e =>
        {
            e.ToTable("SYSTEM_SETTING");
            e.HasKey(s => s.Key);
            e.Property(s => s.Key).HasMaxLength(40).IsUnicode(false);
            e.Property(s => s.Value).HasMaxLength(200);
            e.HasOne(s => s.ChangedBy).WithMany().HasForeignKey(s => s.ChangedById);
        });
        mb.Entity<AuditLog>(e =>
        {
            e.ToTable("AUDIT_LOG");
            e.Property(a => a.ActorRole).HasMaxLength(12).IsUnicode(false);
            e.Property(a => a.Entity).HasMaxLength(40).IsUnicode(false);
            e.Property(a => a.EntityId).HasMaxLength(40).IsUnicode(false);
            e.Property(a => a.Action).HasMaxLength(20).IsUnicode(false);
            e.Property(a => a.Reason).HasMaxLength(300);
            e.HasIndex(a => a.At);
            e.HasOne(a => a.Actor).WithMany().HasForeignKey(a => a.ActorId);
        });

        // Every foreign key is ON DELETE NO ACTION: a hard delete of a referenced row fails instead of
        // cascading into orders (section 2.4.3 note 2).
        foreach (var fk in mb.Model.GetEntityTypes().SelectMany(t => t.GetForeignKeys()))
            fk.DeleteBehavior = DeleteBehavior.NoAction;
    }
}

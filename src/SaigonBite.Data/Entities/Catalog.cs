namespace SaigonBite.Data.Entities;

/// <summary>A cloud kitchen. UC2 Manage Hubs &amp; Capacity (owner 523C0007). FR8-FR11, BR8.</summary>
public class Hub
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string District { get; set; } = "";
    public string StreetAddress { get; set; } = "";
    public decimal Latitude { get; set; }
    public decimal Longitude { get; set; }

    /// <summary>Whole number of concurrent orders, 1 to 200 (A-06). CHECK constraint in the database.</summary>
    public int KitchenCapacity { get; set; }

    /// <summary>Soft delete (FR11): false hides the hub from customers; R2 still lists it for past dates.</summary>
    public bool IsActive { get; set; } = true;
    public DateTime? DeactivatedAt { get; set; }
    public int? DeactivatedById { get; set; }
    public User? DeactivatedBy { get; set; }

    /// <summary>Optimistic concurrency token (NFR5, UC2 E3).</summary>
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();

    public List<HubBrand> HubBrands { get; set; } = new();
    public List<Order> Orders { get; set; } = new();
}

/// <summary>Many-to-many: a hub cooks several brands, a brand runs in several hubs (A-11).</summary>
public class HubBrand
{
    public int HubId { get; set; }
    public Hub? Hub { get; set; }
    public int BrandId { get; set; }
    public Brand? Brand { get; set; }
}

/// <summary>Virtual brand. UC3 (owner 523K0043).</summary>
public class Brand
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string? LogoUrl { get; set; }
    public bool IsDeleted { get; set; }
    public DateTime? DeletedAt { get; set; }
    public List<HubBrand> HubBrands { get; set; } = new();
    public List<MenuItem> MenuItems { get; set; } = new();
}

/// <summary>Menu item. UC3 (owner 523K0043).</summary>
public class MenuItem
{
    public int Id { get; set; }
    public int BrandId { get; set; }
    public Brand? Brand { get; set; }
    public string NameEn { get; set; } = "";
    public string NameVi { get; set; } = "";
    public string Category { get; set; } = "";

    /// <summary>VND, decimal(18,2) (NFR6a).</summary>
    public decimal Price { get; set; }
    public string? ImageUrl { get; set; }
    public bool IsAvailable { get; set; } = true;
    public bool IsDeleted { get; set; }
}

/// <summary>Voucher. UC4 (owner 523C0021). BR9.</summary>
public class Voucher
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public VoucherType Type { get; set; }
    public decimal Value { get; set; }
    public decimal? MaxDiscount { get; set; }
    public decimal MinSubtotal { get; set; }
    public DateOnly ValidFrom { get; set; }
    public DateOnly ValidTo { get; set; }

    /// <summary>BR9: the engine ignores a voucher that is switched off. A business state, not a delete.</summary>
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// FR19 delete, kept apart from <see cref="IsActive"/> on purpose.
    ///
    /// IsActive is a state the admin flips while the voucher still exists — a promotion paused for a
    /// week — and BR9 reads it. This is the record's lifecycle instead. The global query filter hides a
    /// deleted voucher, so applying its code answers "no voucher with that code", while an inactive one
    /// is still found and answers "that voucher is no longer active", which is the message FR20 owes the
    /// customer. One column could not say both things.
    ///
    /// Orders keep pointing at the row by Id, so a deleted voucher still shows correctly in history.
    /// </summary>
    public bool IsDeleted { get; set; }
    public DateTime? DeletedAt { get; set; }
}

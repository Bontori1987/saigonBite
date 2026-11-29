using System.ComponentModel.DataAnnotations.Schema;
using System.Globalization;

namespace SaigonBite.Domain.Entities;

// ASSUMPTION: Duc's schema / Nhi's entities may already contain Brand, MenuItem and Hub.
// If they do, DELETE the duplicate classes here and keep the property names that MenuService and BrandService use.

public class Brand
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public bool IsDeleted { get; set; }          // FR13, FR17: soft-delete only
    public DateTime? DeletedAt { get; set; }
    public string? DeletedBy { get; set; }
    public List<BrandHub> Hubs { get; set; } = new();
    public List<MenuItem> Items { get; set; } = new();
}

/// <summary>Which hubs operate which brand (FR13). Needs an existing Hub entity with Id and Name (UC2, Duc).</summary>
public class BrandHub
{
    public int BrandId { get; set; }
    public Brand Brand { get; set; } = null!;
    public int HubId { get; set; }
}

public class MenuItem
{
    public int Id { get; set; }
    public int BrandId { get; set; }
    public Brand Brand { get; set; } = null!;
    public string NameEn { get; set; } = "";
    public string NameVi { get; set; } = "";
    public string Category { get; set; } = "";
    public decimal Price { get; set; }           // whole VND, > 0 (FR14)
    public string? Description { get; set; }
    public bool IsAvailable { get; set; } = true; // FR16
    public bool IsDeleted { get; set; }          // FR17
    public DateTime? DeletedAt { get; set; }
    public string? DeletedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [NotMapped]
    public string Name => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "vi" && !string.IsNullOrWhiteSpace(NameVi) ? NameVi : NameEn;
}


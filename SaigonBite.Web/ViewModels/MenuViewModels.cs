using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace SaigonBite.Web.ViewModels;

public class MenuItemListVm
{
    public List<MenuItem> Items { get; set; } = new();
    public string? Q { get; set; }
    public int? BrandId { get; set; }
    public string? Category { get; set; }
    public bool? Available { get; set; }
    public List<SelectListItem> Brands { get; set; } = new();
}

public class MenuItemFormVm
{
    public int Id { get; set; }
    [Required(ErrorMessage = "Err.BrandRequired")] public int BrandId { get; set; }
    [Required(ErrorMessage = "Err.CategoryRequired"), StringLength(60)] public string Category { get; set; } = "";
    [Required(ErrorMessage = "Err.NameRequired"), StringLength(150)] public string NameEn { get; set; } = "";
    [StringLength(150)] public string? NameVi { get; set; }
    public decimal Price { get; set; }   // validated in MenuService: whole VND and > 0 (FR14)
    [StringLength(500)] public string? Description { get; set; }
    public bool IsAvailable { get; set; } = true;
    public List<SelectListItem> Brands { get; set; } = new();
}

public class BrandFormVm
{
    public int Id { get; set; }
    [Required(ErrorMessage = "Err.NameRequired"), StringLength(100)] public string Name { get; set; } = "";
    [StringLength(300)] public string? Description { get; set; }
    public List<int> HubIds { get; set; } = new();
    public List<SelectListItem> AllHubs { get; set; } = new();
}

public class BrandListVm
{
    public List<Brand> Brands { get; set; } = new();
    public BrandFormVm Form { get; set; } = new();
}

public class HubMenuVm
{
    public int HubId { get; set; }
    public string HubName { get; set; } = "";
    public string? Q { get; set; }
    public string? Category { get; set; }
    public List<MenuItem> Items { get; set; } = new();
    public List<string> Categories { get; set; } = new();
}

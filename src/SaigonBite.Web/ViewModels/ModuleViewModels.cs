using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;
using SaigonBite.Business.Accounts;
using SaigonBite.Business.Common;
using SaigonBite.Business.Deliveries;
using SaigonBite.Business.Menu;
using SaigonBite.Data.Entities;
using SaigonBite.Domain.Reports;

namespace SaigonBite.Web.ViewModels;

// UC3 Menu and brands (523K0043)
public sealed class MenuItemListVm
{
    public IReadOnlyList<MenuItemRow> Items { get; set; } = Array.Empty<MenuItemRow>();

    /// <summary>Where this page sits in the whole filtered list; feeds the _Pager partial.</summary>
    public PageInfo Page { get; set; } = new(1, PageInfo.DefaultSize, 0);

    public string? Q { get; set; }
    public int? BrandId { get; set; }
    public string? Category { get; set; }
    public bool? Available { get; set; }
    public List<SelectListItem> Brands { get; set; } = new();
}

public sealed class MenuItemFormVm
{
    public int Id { get; set; }
    [Required(ErrorMessage = "Err.BrandRequired")] public int BrandId { get; set; }
    [Required(ErrorMessage = "Err.CategoryRequired"), StringLength(50)] public string Category { get; set; } = "";
    [Required(ErrorMessage = "Err.NameRequired"), StringLength(100)] public string NameEn { get; set; } = "";
    [StringLength(100)] public string? NameVi { get; set; }
    public decimal Price { get; set; }   // validated in MenuService: whole VND and greater than 0 (FR14)
    public bool IsAvailable { get; set; } = true;
    public List<SelectListItem> Brands { get; set; } = new();

    public MenuItemInput ToInput() => new() { Id = Id, BrandId = BrandId, Category = Category, NameEn = NameEn, NameVi = NameVi, Price = Price, IsAvailable = IsAvailable };
}

public sealed class BrandFormVm
{
    public int Id { get; set; }
    [Required(ErrorMessage = "Err.NameRequired"), StringLength(100)] public string Name { get; set; } = "";
    [StringLength(500)] public string? Description { get; set; }
    public List<int> HubIds { get; set; } = new();
    public List<SelectListItem> AllHubs { get; set; } = new();

    public BrandInput ToInput() => new() { Id = Id, Name = Name, Description = Description, HubIds = HubIds };
}

public sealed class BrandListVm
{
    public IReadOnlyList<BrandRow> Brands { get; set; } = Array.Empty<BrandRow>();
    public BrandFormVm Form { get; set; } = new();
}

public sealed class HubMenuVm
{
    public int HubId { get; set; }
    public string HubName { get; set; } = "";
    public string? Q { get; set; }
    public string? Category { get; set; }
    public IReadOnlyList<MenuItemRow> Items { get; set; } = Array.Empty<MenuItemRow>();
    public List<string> Categories { get; set; } = new();
}

// UC5 Accounts
public static class Rx
{
    public const string Phone = @"^0[35789]\d{8}$";          // FR4: 10 digits starting 03/05/07/08/09
    public const string Passport = @"^[A-Za-z0-9]{6,9}$";    // FR4: 6 to 9 letters or digits
}

public sealed class RegisterLocalVm
{
    [Required(ErrorMessage = "Err.NameRequired"), StringLength(100)] public string FullName { get; set; } = "";
    [Required(ErrorMessage = "Err.PhoneInvalid"), RegularExpression(Rx.Phone, ErrorMessage = "Err.PhoneInvalid")] public string Phone { get; set; } = "";
    [Required(ErrorMessage = "Err.PasswordWeak"), MinLength(8, ErrorMessage = "Err.PasswordWeak"), DataType(DataType.Password)] public string Password { get; set; } = "";
}

public sealed class RegisterTouristVm
{
    [Required(ErrorMessage = "Err.NameRequired"), StringLength(100)] public string FullName { get; set; } = "";
    [Required(ErrorMessage = "Err.PassportInvalid"), RegularExpression(Rx.Passport, ErrorMessage = "Err.PassportInvalid")] public string PassportNumber { get; set; } = "";
    [Required(ErrorMessage = "Err.NationalityRequired")] public string Nationality { get; set; } = "";
    [Required(ErrorMessage = "Err.EmailInvalid"), EmailAddress(ErrorMessage = "Err.EmailInvalid")] public string Email { get; set; } = "";
    [Required(ErrorMessage = "Err.PasswordWeak"), MinLength(8, ErrorMessage = "Err.PasswordWeak"), DataType(DataType.Password)] public string Password { get; set; } = "";
}

public sealed class RegisterPageVm
{
    public bool IsTourist { get; set; }
    public RegisterLocalVm Local { get; set; } = new();
    public RegisterTouristVm Tourist { get; set; } = new();
}

public sealed class VerifyVm
{
    public int UserId { get; set; }
    [Required(ErrorMessage = "Err.CodRequired")] public string Code { get; set; } = "";
    public string? DemoCode { get; set; }          // shown on screen because SMS and email are simulated (FR3, A-03)
}

public sealed class UserListVm
{
    public IReadOnlyList<UserRow> Users { get; set; } = Array.Empty<UserRow>();
    public PageInfo Page { get; set; } = new(1, PageInfo.DefaultSize, 0);
    public string? Q { get; set; }
}

public sealed class CreateStaffVm
{
    [Required(ErrorMessage = "Err.NameRequired")] public string FullName { get; set; } = "";
    [Required(ErrorMessage = "Err.EmailInvalid"), EmailAddress(ErrorMessage = "Err.EmailInvalid")] public string Email { get; set; } = "";
    [Required] public string Role { get; set; } = "KitchenStaff";
    public int? HubId { get; set; }
    [Required(ErrorMessage = "Err.PasswordWeak"), MinLength(8, ErrorMessage = "Err.PasswordWeak")] public string Password { get; set; } = "";
    public List<SelectListItem> Hubs { get; set; } = new();
}

// UC6 Deliveries
public sealed record ShipperBoardVm(IReadOnlyList<DeliveryRow> Ready, DeliveryRow? Active);

public sealed record AdminDeliveriesVm(IReadOnlyList<DeliveryRow> Rows, PageInfo Page,
                                       IReadOnlyList<ShipperOption> Shippers, int? HubId, int? ShipperId, OrderStatus? Status);

// R1 Revenue
public sealed record RevenueVm(DateOnly From, DateOnly To, RevenueReport Report);

/// <summary>Resource keys for enum values shown on the UC3 / UC5 / UC6 screens.</summary>
public static class ViewText
{
    public static string PayKey(PaymentMethod m) => m switch
    {
        PaymentMethod.MoMo => "Pay.MoMo",
        PaymentMethod.VNPay => "Pay.VnPay",
        PaymentMethod.ApplePay => "Pay.ApplePay",
        PaymentMethod.PayPal => "Pay.PayPal",
        _ => "Pay.Cod"
    };

    public static string PayKey(SaigonBite.Domain.Pricing.PaymentMethod m) => m switch
    {
        SaigonBite.Domain.Pricing.PaymentMethod.MoMo => "Pay.MoMo",
        SaigonBite.Domain.Pricing.PaymentMethod.VNPay => "Pay.VnPay",
        SaigonBite.Domain.Pricing.PaymentMethod.ApplePay => "Pay.ApplePay",
        SaigonBite.Domain.Pricing.PaymentMethod.PayPal => "Pay.PayPal",
        _ => "Pay.Cod"
    };

    public static string RoleKey(UserRole r) => "Role." + r;
}

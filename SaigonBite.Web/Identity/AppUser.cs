using Microsoft.AspNetCore.Identity;
using SaigonBite.Domain.Pricing;

namespace SaigonBite.Web.Identity;

// ASSUMPTION: the repo uses ASP.NET Core Identity. If Duc's schema has its own Users table instead, tell me and I will switch AccountController to it.
public class AppUser : IdentityUser
{
    public string FullName { get; set; } = "";
    public CustomerType? CustomerType { get; set; }     // Local or ForeignTourist (null for staff/admin)
    public string? PassportNumber { get; set; }          // Tourist only (FR2, FR4)
    public string? Nationality { get; set; }             // Tourist only
    public int? HubId { get; set; }                      // Kitchen Staff belongs to exactly one hub (FR6)
    public bool IsVerified { get; set; } = true;         // false until the 6-digit code is confirmed (FR3)
    public bool IsActive { get; set; } = true;           // false = deactivated by Admin; history is kept (FR6)
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public static class Roles
{
    public const string Admin = "Admin";
    public const string KitchenStaff = "KitchenStaff";
    public const string Shipper = "Shipper";
    public const string Customer = "Customer";
    public static readonly string[] All = [Admin, KitchenStaff, Shipper, Customer];
}
